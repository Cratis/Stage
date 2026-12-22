#!/usr/bin/env bash
# Copyright (c) Cratis. All rights reserved.
# Licensed under the MIT license. See LICENSE file in the project root for full license information.
#
# Serves a rendered, built screen-composition application on its generated backend against a fresh pinned Chronicle
# container, runs the browser scenarios against it and removes everything it started.
#
# usage: run.sh <rendered application directory> <result json path>
#   STAGE_GENERATED_REACT_SCENARIO names another scenario script to run instead of screen-composition.cjs - for example one
#   that asserts a custom package renders. It receives the same environment and may require('playwright') from this folder.
#   The application must already be built: `dotnet build Workspaces.csproj -c Release` and `npm run build`.
# exit:  0 every scenario passed, 1 a scenario found a defect, 2 the scenarios could not run.
set -uo pipefail

application=${1:?usage: run.sh <application directory> <result json path>}
result=${2:?usage: run.sh <application directory> <result json path>}
harness=$(cd "$(dirname "$0")" && pwd)
# The kernel the generated application pins in its own docker-compose.yml, unless overridden.
chronicle_image=${STAGE_GENERATED_REACT_CHRONICLE_IMAGE:-$(grep -oE 'cratis/chronicle:[^[:space:]"]+' "$application/docker-compose.yml" 2>/dev/null | head -n 1)}
if [ -z "$chronicle_image" ]; then
    echo "run.sh: no cratis/chronicle image in $application/docker-compose.yml and STAGE_GENERATED_REACT_CHRONICLE_IMAGE is not set" >&2
    exit 2
fi
container_name="stage-generated-react-$$"
container=""
work=$(mktemp -d "${TMPDIR:-/tmp}/stage-generated-react.XXXXXX") || exit 2
owner=${work##*/}
cidfile="$work/container.cid"
port=${STAGE_GENERATED_REACT_PORT:-19371}
host_pid=""

cleanup() {
    [ -n "$host_pid" ] && kill "$host_pid" 2>/dev/null && wait "$host_pid" 2>/dev/null
    # A failed create may leave no receipt; never fall back to the requested name.
    if [ -s "$cidfile" ]; then
        container=$(cat "$cidfile")
        if [[ "$container" =~ ^[a-f0-9]{64}$ ]] &&
            [ "$(docker inspect --format '{{ index .Config.Labels "cratis.stage.verification.owner" }}' "$container" 2>/dev/null)" = "$owner" ]; then
            # Keep the kernel's own log next to the host log, so a connection failure can be diagnosed from both sides.
            docker logs "$container" > "$result.kernel.log" 2>&1
            docker rm --force --volumes "$container" >/dev/null 2>&1
        fi
    fi
    rm -rf "$work"
}
# A failing cleanup must not replace the run's own exit status (2 = could not run, 1 = found defects).
trap 'cleanup || :' EXIT

could_not_run() {
    echo "could not run: $1"
    # A run that never started leaves no other trace of why: show where the kernel got to.
    if [ -s "$cidfile" ]; then
        echo "--- last 40 lines of the kernel log ---"
        docker logs --tail 40 "$(cat "$cidfile")" 2>&1 || true
    fi
    exit 2
}

[ -f "$application/wwwroot/index.html" ] || could_not_run "$application/wwwroot/index.html is missing; build the frontend first"
[ -d "$harness/node_modules/playwright" ] || could_not_run "run 'npm ci' in $harness first"

docker run --detach --name "$container_name" --cidfile "$cidfile" --label "cratis.stage.verification.owner=$owner" \
    --publish 127.0.0.1::27017 --publish 127.0.0.1::35000 "$chronicle_image" >/dev/null \
    || could_not_run "the pinned Chronicle image $chronicle_image did not start"
container=$(cat "$cidfile")
mongo_port=$(docker port "$container" 27017/tcp | head -n 1 | sed 's/.*://')
chronicle_port=$(docker port "$container" 35000/tcp | head -n 1 | sed 's/.*://')
[ -n "$mongo_port" ] && [ -n "$chronicle_port" ] || could_not_run "the Chronicle container exposed no ports"

# Start the host only once the kernel says it is listening. A client whose first handshakes overlap the kernel's
# startup can stop retrying, so the host would stay unhealthy for the whole run even after the kernel is up.
kernel_ready=0
for _ in $(seq 1 90); do
    # No pipe into grep -q: it stops reading at the match, docker logs then fails on a long log, and pipefail hides the match.
    if [[ "$(docker logs "$container" 2>&1)" == *'Chronicle Server started successfully'* ]]; then
        kernel_ready=1
        break
    fi
    [ "$(docker inspect --format '{{.State.Running}}' "$container" 2>/dev/null)" = "true" ] || break
    sleep 2
done
[ "$kernel_ready" = 1 ] || could_not_run "the Chronicle kernel in $container did not report that it started"

(
    cd "$application" || exit 2
    Cratis__Chronicle__ConnectionString="chronicle://chronicle-dev-client:chronicle-dev-secret@127.0.0.1:$chronicle_port" \
    Cratis__MongoDB__Server="mongodb://127.0.0.1:$mongo_port" \
    exec dotnet run --project Workspaces.csproj -c Release --no-build --urls "http://127.0.0.1:$port"
) > "$result.host.log" 2>&1 &
host_pid=$!

ready=0
for _ in $(seq 1 90); do
    if [ "$(curl --silent --output /dev/null --write-out '%{http_code}' "http://127.0.0.1:$port/healthz")" = "200" ]; then
        ready=1
        break
    fi
    kill -0 "$host_pid" 2>/dev/null || break
    sleep 2
done
if [ "$ready" != 1 ]; then
    # Print why, in the job output rather than only in the uploaded artifact: the host's log without the repeated
    # health-check requests, and the kernel's own log, which shows whether it ever accepted the connection.
    echo "--- $result.host.log, health-check requests left out ---"
    grep -v -e '/healthz' -e "Executing endpoint 'Health checks'" -e "Executed endpoint 'Health checks'" \
        -e 'Health check chronicle with status Unhealthy' -e 'HealthChecks.DefaultHealthCheckService' \
        -e 'AspNetCore.Hosting.Diagnostics' -e 'AspNetCore.Routing.EndpointMiddleware' \
        "$result.host.log" 2>/dev/null | tail -n 150 || echo "(no host log was written)"
    echo "--- last 100 lines of the Chronicle kernel log ($container) ---"
    docker logs --tail 100 "$container" 2>&1 || echo "(the kernel container has no log)"
    could_not_run "the generated host did not become healthy; see $result.host.log"
fi

# The fresh screens app must expose actual Arc observable queries before browser fixtures seed it.
if [ -z "${STAGE_GENERATED_REACT_SCENARIO:-}" ]; then
    python3 "$harness/../verify-observable-query.py" "http://127.0.0.1:$port" "$result.observable" || exit $?
fi

scenario=${STAGE_GENERATED_REACT_SCENARIO:-$harness/screen-composition.cjs}
[ -f "$scenario" ] || could_not_run "the scenario $scenario does not exist"

STAGE_GENERATED_REACT_URL="http://127.0.0.1:$port" \
STAGE_GENERATED_REACT_APPLICATION="$application" \
STAGE_GENERATED_REACT_RESULT="$result" \
NODE_PATH="$harness/node_modules${NODE_PATH:+:$NODE_PATH}" \
    node "$scenario"
exit $?
