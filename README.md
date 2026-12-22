---
title: Cratis Stage
description: Cratis Stage runs supported Cratis Screenplay models as application sandboxes, plans reviewable application source, and checks modeled specifications.
---

<!-- markdownlint-disable MD033 MD041 -->
<div align="center">

# ▶️ Cratis Stage

**Write a Screenplay model, run one command, and use the commands and queries it describes.**

[![Discord](https://img.shields.io/discord/1182595891576717413?label=Discord&logo=discord&logoColor=white)](https://discord.gg/kt4AMpV8WV)
[![Docker](https://img.shields.io/docker/v/cratis/stage?label=Docker&logo=docker&sort=semver)](https://hub.docker.com/r/cratis/stage)
[![Build](https://github.com/Cratis/Stage/actions/workflows/dotnet-build.yml/badge.svg)](https://github.com/Cratis/Stage/actions/workflows/dotnet-build.yml)
[![Publish](https://github.com/Cratis/Stage/actions/workflows/publish.yml/badge.svg)](https://github.com/Cratis/Stage/actions/workflows/publish.yml)
[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

</div>

---

Cratis Stage performs a Cratis Screenplay `.play` model as an application sandbox, so you can try its commands
and queries before implementing the application. Send a command, read the resulting state through a query or screen,
and inspect the recorded events in Cratis Chronicle. Stage executes a supported subset of Screenplay directly,
without generating and building an application first. It is not a production host.

The sandbox uses authored Scene screens when present, or composes default screens from admitted commands and
read models, the views built from events. Runtime admission checks identify behavior Stage cannot execute;
compiling a model does not mean every operation can run.

When you want source to develop further, Stage can plan reviewable
[Cratis Arc](https://github.com/Cratis/Arc) + [Chronicle](https://github.com/Cratis/Chronicle) application artifacts
from the same model. Its separate specification runner checks the expectations declared in the model and writes
structured results. Starting the sandbox does not run those specifications, and an unsupported outcome is not a pass.
A broken specification does not prevent an otherwise valid model from running: status diagnostics retain its original
errors, while requests to run that specification or a scope containing it are refused. Healthy specifications can still
run individually. Whole-model errors still prevent hosting, and standalone compilation and verification remain strict.

Stage is part of the Cratis model-first layer: [Screenplay](https://github.com/Cratis/Screenplay) is
the modeling language, [Studio](https://github.com/Cratis/Studio) the paid collaborative modeling product,
[Scene](https://github.com/Cratis/Scene) the platform-neutral UI model, and
[Prologue](https://github.com/Cratis/Prologue) captures existing system behavior into event models. What Stage
renders is an event-sourced application using command query responsibility segregation (CQRS), built on Cratis Arc and Chronicle, the Cratis event-sourcing
database and runtime.

## Start here

With the [Cratis CLI installed](https://www.cratis.io/cli/getting-started/), Docker running, and a complete model in
`./screenplays`, start a session:

```bash
cratis run ./screenplays
```

For a model without declared authentication, open the application at `http://localhost:9090/` and its interactive
API reference, Scalar, at `http://localhost:9090/scalar/v1`. Check `/stage/status` and `/stage/semantic/admission`
for refusals first. Then submit a supported command using its exposed schema and query or view the resulting state. Follow the
[disposable-session walkthrough](Documentation/docker/index.md#start-a-disposable-session) for prerequisites,
private loopback bindings, the Docker alternative, and event inspection. Models declaring authentication use the
[CLI's authenticated stack](https://www.cratis.io/cli/reference/run/).

Keep the sandbox private: the standalone CLI binds to loopback by default; `--allow-remote` adds no authentication.
The bundled Chronicle kernel has authentication disabled and uses in-memory storage. Replacing the container loses
session state; it is not durable application hosting.

For source you can review and develop further, follow
[Plan artifacts from Screenplay sources](Documentation/reference/plan-from-sources.md). The
`Cratis.Stage.Rendering.Cratis` package owns target versions and scaffolding; your caller chooses names and scope,
then reviews the planned bytes and diagnostics before publication.

- [Explore the Stage overview](Documentation/index.mdx) for the three paths and their limits.
- [Check modeled behavior](Documentation/docker/spec-runner.md#run-semantic-specifications) with `--engine semantic`.
  Read the report outcomes: exit `0` means the report was written, not that every specification passed.
- [Start a disposable session](Documentation/docker/index.md#start-a-disposable-session) to call a supported model API.
  You need an existing model; an empty mounted folder exits before startup.

Review generated output and test the resulting application separately; neither a
model specification run nor a disposable session establishes application correctness.

## Authoritative input

The authoritative input is Screenplay source: a `.play` file or a folder containing `.play` files. The host and
specification runner compile the selected file alone, or compile every `.play` file beneath the selected folder
as one application. Stage's contract models are internal/tooling seams produced from that compilation; an
`event-model.json` file is not the current startup or rendering contract.

```mermaid
flowchart LR
    Play[["📄 Screenplay<br/>*.play files"]]
    Play -->|compile once| Runtime["▶️ partial runtime<br/>Arc + Chronicle API"]
    Play -->|translate| Scene["🖥️ Scene model<br/>Scene.React frontend"]
    Play -->|compile| Specs["🧪 model specification runner<br/>results.json"]
    Play -->|compile| Renderer["🎨 Cratis renderer<br/>C# application source"]
```

Stage is independent of Studio. Studio, the Cratis CLI, and other tooling can supply the same Screenplay source
without Stage depending on any one authoring environment.

## Current scope

### Renderer — highest priority

Stage v1 has exactly one forward-rendering target: `cratis`. The `Cratis.Stage.Rendering.Cratis` package owns the
complete pure target policy through the `CratisRendering` facade: target `cratis`, renderer version `1`, exact
dependency pins, exact scaffold inputs, profile creation, and planning. The Cratis CLI and Studio's in-memory preview
must consume this facade with only the executable semantic model, execution plan, semantic scope, and explicit
project/root-namespace options; neither caller should copy target policy.

`CratisRendering.Plan(...)` returns the existing destination-independent `ArtifactRenderPlan` with normalized
paths, exact bytes, SHA-256 hashes, and typed diagnostics. Callers supply destination-independent project and root
namespace names; the facade derives every target, renderer, profile, package, and runtime version itself:

```csharp
var options = new CratisRenderingOptions("Projects", "Projects");
var scope = new ArtifactRenderScope(ArtifactRenderScopeKind.Application, model.Application.Id);
var plan = CratisRendering.Plan(model, executionPlan, scope, options);
```

`ProjectName` controls the project and solution file names; `RootNamespace` controls the project setting and
all generated semantic C# source, imports, and specification namespaces. For example,
`new CratisRenderingOptions("BackendHost", "Acme.projectAPI")` keeps that exact dotted namespace and casing,
even when the semantic application is named `Projects`. Module, feature, and slice plans use the same namespace
as the application plan. Neither the application display name nor a destination folder overrides this option.

The plan must be published only when `plan.Success` is `true`. A failed plan carries diagnostics and **no candidate
artifacts**. Callers that need the immutable package-owned profile for a lower-level `ArtifactRenderRequest` can use
`CratisRendering.CreateProfile(...)`; they must not reconstruct or modify it. The planner rejects changed identities,
versions, input rosters, bytes, and hashes.

The underlying `IArtifactRenderPlanner` performs no file system, process, network, environment, clock, or random
access. The currently admitted vertical includes concepts, composite types, one command/event production path,
one-instance projection state, an optional snapshot lookup, and modeled specifications. Unsupported reachable
semantics block publication instead of producing thinner code.

Generated state-change commands implement `ICanProvideEventSourceId` using the resolved semantic `produces for`
property, rather than property names or discovery order. Primitive String/Uuid destinations remain `string`/`Guid`;
identity concepts retain their implicit conversion, and other scalar destinations use Arc's `ToString()` value
semantics. Events are still appended through the event returned by `Handle()`. Generated acceptance specs assert
both the destination event-source ID and event payload. `Common` imports follow the types declared in each artifact
and the constructors actually emitted in command specification values, not unrelated application concepts.

Application scope adds exactly eight deterministic backend scaffold artifacts: `Directory.Build.props`,
`Directory.Build.targets`, `Directory.Packages.props`, the project and solution files, `Program.cs`,
`appsettings.json`, and `docker-compose.yml`. The local MSBuild and central-package boundaries isolate the generated
application from parent repositories. `Program.cs` remains active in Debug beside inline generated specifications;
the project locally suppresses only their expected CS7022 entry-point warning. The profile pins .NET 10 and the
Cratis/Arc, Cratis.Chronicle and test package versions Stage itself builds with (`Directory.Packages.props`), plus the
matching `cratis/chronicle:<version>-development` image. The explicit client reference keeps the client matched to the
image instead of relying on the metapackage's transitive Chronicle dependency. Rendered applications disable reverse
code-to-model extraction because their source `.play` model is authoritative. The frontend scaffold pins the
`@cratis/*` packages the Stage frontend builds with (`Source/Frontend/package.json`), with Arc on the same version as
the backend. It emits no repository
marker, floating version, random identifier, or destination-specific value.

`CratisRendering.PlanScaffold(...)` produces a buildable first-run application without a model render.
Run `npm install` and `npm run build` to type-check and build its frontend. Until an application render emits
`src/stage.ts`, the frontend shows “Nothing to show yet”. It discovers that module with an eager Vite import,
so subsequent builds use the rendered Scene, proxy routes, bindings, and strings without changing the entry point.
The scaffold does not claim ownership of `src/stage.ts` or `src/stage-scene.json`.

The scaffold leaves an unmanaged `Customizations/` seam for hand-written code. `Program.cs` calls optional
`ConfigureServices` and `ConfigureApplication` partial methods, the project imports
`Customizations/Dependencies.props` when it exists, and the frontend loads `Customizations/styles.css` after the
managed `@cratis/components/tokens` and `styles` imports (the scaffold does not import `theme`). No plan contains a
`Customizations/` path and the planner never reads one. See
[Customize a rendered application](Documentation/guides/customize-rendered-application.md).

A profile may also carry one authored `scene.json`. Before planning, its version must equal the Cratis target
version; its bytes must be valid UTF-8 JSON with no duplicate member names; the root must hold `uiProfiles`,
`themes`, `layouts`, `screenTemplates`, `dialogTemplates`, and `screens` arrays; and every screen must be an object
with a string `name` and a `slotContent` object whose slots are arrays of objects. A violation fails with
`STAGE-CRATIS-001` and no candidate artifacts. This checks wire shape only: it does not resolve components or
bindings, or prove that the Scene matches the modeled revision.

The generated compose contract intentionally binds local ports `27017` and `35000`. Start it with
`docker compose up --detach --wait`, which waits for Chronicle's healthcheck, then run the generated project and probe
`/healthz`. The event store keeps its data in the
named volumes `chronicle-data` and `chronicle-config`, so events and read models survive `docker compose down` and
`up`, container recreation, and regenerating the application into the same folder. Only
`docker compose down --volumes` deletes them; use it when you want to start from an empty store. Isolated automation can instead map both container ports to Docker-assigned
loopback ports and override `Cratis__MongoDB__Server` and `Cratis__Chronicle__ConnectionString` for the generated
host. This avoids colliding with an existing MongoDB or Chronicle service without changing the generated compose
contract.

The published syntax-based `IRenderer` and optional `Cratis.Stage.Rendering.Cratis.Scaffolding` package are
legacy-only direct-write compatibility paths. Direct rendering has no managed staging or safe stale-file removal;
a failure can leave its target **unsafe and incomplete**. New CLI and Studio rendering must use `CratisRendering`,
not the legacy renderer.

The legacy renderer checks each projection before it emits the slice. A block that model-bound attributes cannot
express faithfully, such as `all`, root-level `clear with`, or a `join`/`every`/`remove via join` inside `children` or `nested`,
fails with `STAGE-CRATIS-PROJECTION-001`, and no artifact is written for the affected slice. It is no longer
rendered as a `// TODO` or a thinner projection. `CratisRendering`'s executable semantic model (ESM) projection
capability is unchanged: this adds no ESM support for these blocks.

### Direct runtime — partial

The `cratis/stage` image is a disposable sandbox containing the Stage host and an in-memory Chronicle kernel. It
loads a `.play` file or folder and exposes the runtime surfaces Stage currently implements. This path is not a
complete executable implementation of the Screenplay language and should not be treated as a generated
production application.

A model's `seed` blocks (see the Screenplay seeding documentation) are appended when the sandbox starts, so a played application begins with the
reference data and demo records it declares - a shop with its products, for example. Each event source id is seeded once: a source that already
has events is left alone, so a restart never doubles the data. The seeded events flow through the projections like any other event. A seed entry the
model cannot hold (an event it does not declare, a property the event lacks, a value that is not a literal, a required value left out) is not
appended, and `/stage/status` reports it as a `STAGE-SEED-nnn` note instead of refusing the application.

The default semantic engine evaluates modeled validation, requirements and authorization before accepting an
admitted command, evaluates modeled authorization for admitted queries, and refuses unsupported constructs. See
[semantic execution](Documentation/docker/index.md#opt-in-to-semantic-execution) for admission, command execution,
and in-process read models. The semantic engine runs C# command handler bodies, inline or from a file, that return
the events of their unconditional `produces` lines. Described handlers, non-C# handlers, `may produce` and
conditional productions beside a handler are still refused. A body can run more than once per request, so it must
be pure. The projection registration and unenforced authorization described in the next three
paragraphs belong only to the deprecated `eventmodel` engine (`Stage__Runtime__Engine=eventmodel`).

Legacy runtime projection definitions follow Chronicle's `ProjectionDefinitionSyntaxVisitor`. `nested` becomes a scalar
nested definition, including `nested` inside `nested`; `all` subscribes the projection to all events; `every` inside a
child merges into that child's existing mappings and keeps their auto-map setting unless it sets its own; and other
inherited auto-map settings resolve from the root projection. Before registration, visitor expressions that the
pinned Chronicle engine resolves differently, such as `$causedBy` and typed composite keys, are translated to the
engine's forms. Ambiguous compatibility translations fail registration rather than guessing. Explicit projection
`sequence` declarations are rejected during model loading; Stage does not silently replace them with the event log.
Definition conformance does not establish execution support for literal or template mappings in the pinned sandbox;
those remain runtime limitations.

Legacy runtime commands evaluate their modeled `produces` mappings, append the resulting facts to Chronicle,
and echo the payload as the response. Before appending, they check required properties and a supported subset
of declarative validation: `not empty`, numeric bounds and comparisons, exact text length, and literal regular
expressions. See [Legacy-engine command validation](Documentation/docker/index.md#legacy-engine-command-validation)
for rule behavior and exclusions. Modeled command authorization is not enforced by this legacy path.

The legacy engine does not evaluate modeled query authorization: it answers queries from the session's own
in-memory Chronicle data. Query-pipeline rejections still prevent reading or returning data. Generated
applications use the renderer's admitted Arc authorization contracts instead.

With either engine, modeled policy evaluation is only as meaningful as the caller it is given, and the sandbox
is not production authentication. The Docker sandbox enables
[sandbox identity](Documentation/docker/index.md#sandbox-identity): every `/api/**` caller acts as one
server-selected persona, without login. Models declaring authentication run behind the CLI's AuthProxy, where
Stage trusts the unsigned identity headers AuthProxy forwards instead of playing a persona; that is safe only
when every request arrives through AuthProxy. [Read-model diagnostics](Documentation/docker/index.md#browse-read-models-in-a-semantic-session)
expose the whole session regardless of modeled query authorization. Keep the sandbox behind an authenticated
host or bind its published ports to loopback, as in the examples below; loopback binding is not authentication.

The host serves a browser bundle at `/`. It obtains `/stage/scene` and renders modeled screen content through
`@cratis/scene.react`. The semantic host combines syntax-authored presentation with its admitted semantic model. Screen
navigation works for translated navigation intents. For canvas models without explicit screens, the sandbox
synthesizes query views and command forms using the routes registered by Arc. Default scenes with
String/Guid scalar commands declare exact proxy-named inputs (including required Guid identifiers) and a submit
action; unsupported combinations show a diagnostic rather than a partial form. Authored screens take precedence.
The standalone generated frontend pins Scene 4.2.0 for explicit command inputs, but native builds do not
prove browser command submission or readback. This playback frontend is distinct from a standalone generated
application and does not imply complete modeled UI or authorization support.

Screenplay 6 slots and outlets translate into Scene 5. A slot keeps its role (`page`, `pane` or `panel`) and whether
it is `routed [by <param>]`; an outlet (actions, filters, tabs, stats or navigation) keeps its defaults, refinements
and contributions, and a hook keeps where it `opens` (`runs` directly, a dialog, a drawer or a slot). In the running
application a routed slot is a route segment, so opening a screen in it changes the address and a reload or a shared
link restores it; the chosen tab of the slot an outlet of tabs owns is a segment, and the filters of a routed page are
query parameters. Opening a screen in a routed slot and choosing a tab are history entries that back and forward move
through, a filter replaces the current entry, and dialogs, drawers and panels never change the address. A `runs` hook issues its command with the resolved inputs, honors `confirm`, and refreshes the
page's queries. See [Default Scene composition](Documentation/reference/default-scene-composition.md).

### Specification runner — model-level verification

`cratis/stage-specrunner` is a run-to-completion job. It compiles the `.play` files, checks the modeled
specifications against the model, writes `results.json`, and exits. Verification is currently model-level: it
checks the modeled facts and expectations but is not a substitute for behaviorally executing every slice against
a live runtime.

## Projects

| Project                               | Package / image                             | Purpose                                                                                                                                                              |
| ------------------------------------- | ------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Source/Contracts`                    | `Cratis.Stage.Contracts`                    | Contract models and converters produced from compiled Screenplay syntax, specification results, and Scene/render-plan contracts used by Stage tooling.               |
| `Source/Rendering.Cratis`             | `Cratis.Stage.Rendering.Cratis`             | Cratis-specific backend renderer with method-specific query authorization and explicit failed-operation signaling; direct-write targets remain unsafe after failure. |
| `Source/Rendering.Cratis.Scaffolding` | `Cratis.Stage.Rendering.Cratis.Scaffolding` | Optional Cratis template scaffolding around rendered source.                                                                                                         |
| `Source/Stage`                        | `Cratis.Stage`                              | Partial direct runtime engine: dynamic API types, command handling, Chronicle registration, specification strategies, and fail-closed modeled query performers.      |
| `Source/Host`                         | `cratis/stage`                              | Disposable HTTP host paired with an in-memory Chronicle kernel for direct runtime exploration.                                                                       |
| `Source/Frontend`                     | bundled in `cratis/stage`                   | Scene.React browser surface translated from the sandbox's Screenplay source.                                                                                          |
| `Source/SpecRunner`                   | `cratis/stage-specrunner`                   | Container job for model-level specification verification and `results.json` output.                                                                                  |

## Running the sandbox

Mount a folder containing one or more `.play` files:

```bash
docker run --rm \
    -p 127.0.0.1:9090:9090 \
    -p 127.0.0.1:35000:35000 \
    -v "$PWD":/eventmodel:ro \
    cratis/stage:latest
```

For a single file, mount only the selected file and pass its container path:

```bash
docker run --rm \
    -p 127.0.0.1:9090:9090 \
    -p 127.0.0.1:35000:35000 \
    -v /path/to/invoicing.play:/eventmodel/input.play:ro \
    cratis/stage:latest /eventmodel/input.play
```

The Stage frontend and API are exposed on port `9090`; the API reference is `/scalar/v1`, the translated Scene
contract is `/stage/scene`, and the Chronicle Workbench is exposed on port `35000`. The entrypoint takes a model
file or folder as its first argument, defaulting to `/eventmodel`. Both the runtime event model and Scene come
from the same compilation of that input. Deployment configuration is read from `cratis-stage.json`, with its path
overridable through `STAGE_CONFIG`.

A warm container (`STAGE_WARM=true` or `--warm`) starts without requiring model files. Handoff requires the
[dedicated in-memory Chronicle kernel](Documentation/docker/index.md#start-without-a-model) started by the container.
After a successful handoff, the supervisor restarts only Stage against `/eventmodel`; the Chronicle process stays warm.

## Running modeled specifications

```bash
docker run --rm \
    -v /path/to/screenplays:/model:ro \
    -v /path/to/results:/output \
    cratis/stage-specrunner:latest
```

The runner accepts `--model <file-or-folder>` and `--output <file>`, with optional `--slice <guid>` and `--spec <guid>`
filters. The container defaults to `/model` and `/output/results.json`. To select one file, mount
`/path/to/invoicing.play:/model/input.play:ro` and pass `--model /model/input.play --output /output/results.json`.
Implementation `file` references remain symbolic: the loader does not open or execute them or require mounting
their parent folder. Input errors exit with code `1` without writing results; any existing output is left intact.

Full container, URL, specification-result, and render-plan documentation lives in
[Documentation](Documentation/index.mdx). Framework maintainers can use the
[renderer target guide](Documentation/guides/build-renderer-target.md) to implement another deterministic Screenplay-to-code target.
Application developers can [customize a rendered application](Documentation/guides/customize-rendered-application.md)
without editing managed files.

## Building

The runtime compatibility check enforces the Host's exact Chronicle release version against all three client pins
in `Directory.Packages.props`, plus the required `-development` image flavor. That flavor preserves the compiled
DEVELOPMENT behavior and shell/apt/tini tools Stage needs; the bare-version image is chiseled. Regressions reject
both the previous mismatched release and a matching release with the wrong flavor.
This is a bounded source-pin policy, not an MSBuild evaluator or a live kernel handshake. In this file it requires
one canonical, unconditional literal Include per protected client, rejects protected Update/Remove and case-variant
duplicates, and fails closed on nonliteral or multi-ID PackageVersion targets (including properties, item expressions,
wildcards, and semicolon lists). It does not establish safety against arbitrary external MSBuild imports, command-line
properties, or project-level overrides. SpecRunner performs model-level verification without a
Chronicle kernel; its ASP.NET 11 base matches SpecRunner's `net11.0` target. Neither check changes the distinct
generated application's separate runtime profile.

After updating the three client packages together, synchronize the repository Host pin with:

```shell
python3 Verification/verify-runtime-compatibility.py --synchronize
```

This command shares the guard's literal-pin policy, derives `<client-version>-development`, and changes only the
image token in the single final Chronicle `FROM` in `Source/Host/Dockerfile`, preserving other bytes and line endings.
The literal policy rejects heredocs, non-default escape directives, and continued `FROM` text rather than treating
embedded content as a build stage. It requires Python 3 and curl. Before writing, it resolves the exact public Docker Hub manifest through anonymous
metadata requests (no Docker credentials, image pulls, or containers). Each of the two requests has a 5-second connect
and 15-second total timeout, with a 20-second process cap and no retries or redirects; curl configuration is ignored.
The final HTTP response must identify a supported OCI/Docker manifest media type and one SHA-256 digest.
Missing images, registry failures, timeouts, malformed/indirect pins, and mismatched clients fail without writes.
The candidate is validated before writing and the repository pins are read back and validated before success.
An already-aligned pin is not rewritten, but its image is still resolved. No package pins or generated-application
profile files are changed. The default guard and `--self-test` remain offline; synchronization regressions inject a resolver.

Scheduled and manual package updates run this synchronizer and its self-tests after dependency updates, before any
build. The caller pins the reviewed shared workflow by commit and opts into pull-request publication: the package
and Host changes are validated together, then proposed with a `patch` label for review instead of pushed directly
to main. A failed synchronization/build, changed candidate, or advanced base blocks publication; no automatic merge
or unvalidated retry occurs. `PAT_WORKFLOWS` must permit branch and pull-request creation and trigger ordinary PR
checks. The shared bootstrap excludes Stage so it cannot overwrite this repository-owned workflow or its pin.

The container supervisor check uses Python 3 and Bash with fake kernel and host processes; it does not start Docker.

```shell
python3 Verification/verify-runtime-compatibility.py --self-test
python3 Verification/verify-stage-entrypoint.py
npm ci --prefix Source/Frontend
npm run build:clean --prefix Source/Frontend
npm test --prefix Source/Frontend
dotnet build -c Debug
dotnet test -c Debug --no-build
dotnet build -c Release
```

For local frontend edits, use `npm run build --prefix Source/Frontend` to reuse the Runtime and host build outputs.
Use `npm run build:clean --prefix Source/Frontend` to rebuild both from scratch, as CI does. From `Source/Frontend`,
add `--workspace @cratis/stage.runtime` to either command to build only the Runtime package and type-check its specs.

Inner-loop builds may use `-p:RunAnalyzers=false`, but analyzer-complete Debug and Release gate builds remain mandatory before pushing.

`dotnet test` needs a Chronicle source checkout for the projection conformance specs. They compile Chronicle's actual
`ProjectionDefinitionSyntaxVisitor` in memory against the released `Cratis.Chronicle.Infrastructure` package and
compare its definitions with Stage's. This checks definition equivalence for the corpus, not full kernel runtime behavior. The specs
use `CHRONICLE_SOURCE_ROOT` when set and otherwise `../Chronicle` beside this repository; if the source is missing,
they fail rather than skip. CI fetches a fixed Chronicle commit (see `.github/workflows/dotnet-build.yml`). To point
at an existing checkout elsewhere:

```shell
CHRONICLE_SOURCE_ROOT=/path/to/Chronicle dotnet test -c Debug
```

The Rendering.Cratis specs build and test generated applications in their own `dotnet` and `npm` processes. Locally,
each test project (Rendering.Cratis and Conformance.Specs count separately) runs one of those processes at a time
and caps each `dotnet build` or `dotnet test` at three MSBuild nodes. CI spec shards set
`STAGE_MAX_PARALLEL_APP_BUILDS` to `2`. Set `STAGE_MAX_PARALLEL_APP_BUILDS` to raise the per-project limit:

```shell
STAGE_MAX_PARALLEL_APP_BUILDS=2 dotnet test Source/Rendering.Cratis/Rendering.Cratis.csproj -c Debug
```

Set `STAGE_GENERATED_APP_TIMINGS` to a TSV path (one path per test project) to record the caller, tool and verb,
configuration, slot wait and slot hold seconds; CI shards include it in their `specs-*` artifacts.
Set `STAGE_GENERATED_APP_BINLOG=1` to keep a binlog per build/restore in the spec's evidence directory.

Release treats warnings as errors. Both Dockerfiles consume prebuilt, framework-dependent publish output;
`./dockerize.sh` publishes the host and specification runner and then builds both images.

## The Cratis ecosystem

This project is part of [Cratis](https://www.cratis.io) — a platform for building event-sourced and CQRS applications.
Stage is MIT licensed. Studio is a separate paid product, open for sign-up with a 14-day free trial and per-seat pricing.

- **[Chronicle](https://github.com/Cratis/Chronicle)** — event-sourcing database and runtime. Microsoft Orleans-based kernel, pluggable storage (MongoDB default; PostgreSQL, SQL Server, SQLite, in-memory), language-agnostic gRPC contracts. [Docs](https://www.cratis.io/chronicle/)
- **Chronicle clients** — first-class [.NET SDK](https://github.com/Cratis/Chronicle), plus [TypeScript](https://github.com/Cratis/Chronicle.TypeScript), [Kotlin/Java](https://github.com/Cratis/Chronicle.Kotlin), and [Elixir](https://github.com/Cratis/Chronicle.Elixir); [Python](https://github.com/Cratis/Chronicle.Python) coming soon. AI agents connect through the [Chronicle MCP server](https://github.com/Cratis/Chronicle.Mcp).
- **[Arc](https://github.com/Cratis/Arc)** — opinionated CQRS framework for ASP.NET Core with commands, queries, validation, authorization, and TypeScript proxy generation. Works without event sourcing. [Docs](https://www.cratis.io/arc/)
- **[Components](https://github.com/Cratis/Components)** — React components aligned with Arc patterns. [Docs](https://www.cratis.io/components/)
- **[CLI](https://github.com/Cratis/cli) + Workbench** — inspect and diagnose Chronicle from the terminal or the browser. [Docs](https://www.cratis.io/cli/)
- **Model-first layer** — [Screenplay](https://github.com/Cratis/Screenplay), Stage (this repository), [Scene](https://github.com/Cratis/Scene), and [Prologue](https://github.com/Cratis/Prologue); [Studio](https://github.com/Cratis/Studio) is an optional paid workspace built on Chronicle. Studio's Play uses Stage.
- **Supporting** — [Fundamentals](https://github.com/Cratis/Fundamentals), [Specifications](https://github.com/Cratis/Specifications), [Synopsis](https://github.com/Cratis/Synopsis), [Lens](https://github.com/Cratis/Lens), [Narrator](https://github.com/Cratis/Narrator), and free [AI tooling](https://github.com/Cratis/AI); [Ensemble](https://github.com/Cratis/Ensemble) coming soon
- **[Samples](https://github.com/Cratis/Samples)** — runnable event sourcing and CQRS samples for the whole stack

Stage's MIT license does not imply that every Cratis product is free; Studio is paid.

---

<div align="center">

_Part of the [Cratis](https://www.cratis.io) platform · Licensed under the [MIT license](LICENSE)_

</div>
