// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_ExtensionActivator.when_activating_a_container_backend;

public class and_inspecting_the_assigned_port_fails : a_container_activation
{
    ExtensionActivator _activator = null!;
    ActivationOutcome _outcome = null!;
    bool _containerStopped;
    bool _containerRemains;

    async Task Establish() => _activator = await Prepare("exit 7");

    async Task Because()
    {
        _outcome = await _activator.Activate("Mail", ActivationReason.Invocation, CancellationToken.None);
        _containerStopped = File.Exists(Path.Combine(_scripts, "stopped"));
        _containerRemains = File.Exists(Path.Combine(_scripts, "owned"));
    }

    async Task Destroy() => await _activator.DisposeAsync();

    [Fact] void should_refuse_activation() => Assert.Null(_outcome.Endpoint);
    [Fact] void should_name_the_read_back_failure() => _outcome.Refusal.ShouldContain("inspect the assigned host port");
    [Fact] void should_stop_and_remove_the_failed_container() => (_containerStopped, _containerRemains).ShouldEqual((true, false));
}
