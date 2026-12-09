// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_BackendRuntimes.when_a_shared_backend_fails_to_start;

public class and_cleanup_fails : a_process_tier
{
    Exception? _failure;

    async Task Because()
    {
        var host = Script(
            "host",
            """
            while read cmd system port folder; do
              echo "failed $system refused"
            done
            """);
        _options.Execution.Hosts["dotnet"] = new() { Command = host };

        // Closing stdin still lets this fixture exit, but creating the stop deadline throws.
        _options.Execution.StopTimeout = TimeSpan.FromMilliseconds(-2);
        var package = await LoadBackend();
        using var runtime = new SharedHostBackendRuntime(Options, Logger<SharedHostBackendRuntime>());

        _failure = await Record.ExceptionAsync(() => runtime.Start(Launch("Mail", package, ExecutionTier.SharedHost, Listen()), CancellationToken.None));
    }

    [Fact] void should_report_the_start_failure() => _failure.ShouldBeOfExactType<BackendStartException>();
}
