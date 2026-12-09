// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_BackendRuntimes;

public class when_replacing_a_container : a_process_tier
{
    const string OwnedId = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    const string ForeignId = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    const string ReplacementId = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    async Task should_replace_only_its_own_container_and_only_if_cleanup_succeeds(bool permitsRemoval)
    {
        _options.Execution.Containers["Mail"] = new() { Command = ContainerClient(permitsRemoval), Image = "mail:1" };
        var runtime = new ContainerBackendRuntime(Options, Logger<ContainerBackendRuntime>());
        var package = await LoadBackend();
        var first = await runtime.Start(Launch("Mail", package, ExecutionTier.Container, Listen()), CancellationToken.None);
        await Wait(Path.Combine(_scripts, "owned"));
        await first.DisposeAsync();

        var (replacement, refusal) = await StartReplacement();
        await using var running = replacement;
        File.Exists(Path.Combine(_scripts, "foreign")).ShouldBeTrue();
        File.Exists(Path.Combine(_scripts, "owned")).ShouldEqual(!permitsRemoval);
        File.Exists(Path.Combine(_scripts, "removal-attempted")).ShouldBeTrue();
        File.Exists(Path.Combine(_scripts, "replacement")).ShouldEqual(permitsRemoval);
        (refusal is not null).ShouldEqual(!permitsRemoval);

        async Task<(StartedBackend? Backend, BackendStartException? Refusal)> StartReplacement()
        {
            try
            {
                return (await runtime.Start(Launch("Mail", package, ExecutionTier.Container, Listen()), CancellationToken.None), null);
            }
            catch (BackendStartException exception)
            {
                return (null, exception);
            }
        }
    }

    string ContainerClient(bool permitsRemoval) => Script(
        "docker",
        $$"""
        cd "{{_scripts}}" || exit 1
        case "$1" in
          create|run)
            if [ -e foreign ]; then
              test ! -e owned || exit 1
              echo {{ReplacementId}} > replacement
              echo {{ReplacementId}}
            else
              # A second container impersonates the original label but has its own ID.
              test "$2" = --label || exit 1
              echo "$3" > foreign
              echo "$3" > owned
              echo {{OwnedId}}
            fi
            if [ "$1" = run ]; then exec sleep 300; fi ;;
          start) exec sleep 300 ;;
          stop) exit 0 ;;
          ps)
            case "$6" in
              label=*)
                if [ -e owned ] && [ "$(cat owned)" = "${6#label=}" ]; then echo {{OwnedId}}; fi
                if [ -e foreign ] && [ "$(cat foreign)" = "${6#label=}" ]; then echo {{ForeignId}}; fi ;;
              id={{OwnedId}}) if [ -e owned ]; then echo {{OwnedId}}; fi ;;
              *) exit 1 ;;
            esac ;;
          rm)
            : > removal-attempted
            {{(permitsRemoval ? "true" : "false")}} || exit 1
            shift 3
            for id in "$@"; do
              case "$id" in
                {{OwnedId}}) rm owned ;;
                {{ForeignId}}) rm foreign ;;
                *) exit 1 ;;
              esac
            done ;;
        esac
        """);
}
