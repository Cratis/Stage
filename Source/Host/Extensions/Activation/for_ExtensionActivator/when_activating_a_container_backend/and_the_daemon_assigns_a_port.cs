// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_ExtensionActivator.when_activating_a_container_backend;

public class and_the_daemon_assigns_a_port : a_container_activation
{
    ExtensionActivator _activator = null!;
    Uri _assignedAddress = null!;
    ActivationOutcome _outcome = null!;
    string _published = string.Empty;

    async Task Establish()
    {
        _assignedAddress = Listen();
        _activator = await Prepare($"echo {_assignedAddress.Port}");
    }

    async Task Because()
    {
        _outcome = await _activator.Activate("Mail", ActivationReason.Invocation, CancellationToken.None);
        _published = await File.ReadAllTextAsync(Path.Combine(_scripts, "published"));
    }

    async Task Destroy() => await _activator.DisposeAsync();

    [Fact] void should_let_the_daemon_choose_the_host_port() => _published.ShouldEqual($"127.0.0.1::{ContainerBackendRuntime.ContainerPort}");
    [Fact] void should_activate_at_the_address_reported_by_the_daemon() => (_outcome.Endpoint?.Address).ShouldEqual(_assignedAddress);
}
