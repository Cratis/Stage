// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Activation.for_ExtensionActivator;

public class when_the_port_of_a_backend_is_taken : an_activator
{
    readonly List<TcpListener> _others = [];
    ActivationOutcome _takenOnce = null!;
    ActivationOutcome _alwaysTaken = null!;
    int[] _portsForTakenOnce = [];
    int _startsForAlwaysTaken;

    async Task Because()
    {
        await Prepare(string.Empty, [], "Mail", "Billing");
        _runtime.Starting = launch =>
        {
            _runtime.Failure = _runtime.Starts.Count == 1 ? "the address is in use" : null;
            if (_runtime.Failure is not null) Take(launch);
        };
        _takenOnce = await _activator.Activate("Mail", ActivationReason.Invocation, CancellationToken.None);
        _portsForTakenOnce = [.. _runtime.Starts.Select(launch => launch.Address.Port)];

        _runtime.Starts.Clear();
        _runtime.Failure = "the address is in use";
        _runtime.Starting = Take;
        _alwaysTaken = await _activator.Activate("Billing", ActivationReason.Invocation, CancellationToken.None);
        _startsForAlwaysTaken = _runtime.Starts.Count;
    }

    void Destroy()
    {
        foreach (var other in _others) other.Stop();
    }

    [Fact] void should_start_the_backend_on_another_port() => _portsForTakenOnce.Distinct().Count().ShouldEqual(2);
    [Fact] void should_reach_the_backend_on_the_port_it_listens_on() => _takenOnce.Endpoint!.Address.Port.ShouldEqual(_portsForTakenOnce[^1]);
    [Fact] void should_give_up_when_every_port_is_taken() => _startsForAlwaysTaken.ShouldEqual(3);
    [Fact] void should_refuse_with_the_reason_when_every_port_is_taken() => (_alwaysTaken.Endpoint, _alwaysTaken.Refusal).ShouldEqual((null, "the address is in use"));

    void Take(BackendLaunch launch)
    {
        var other = new TcpListener(IPAddress.Loopback, launch.Address.Port);
        other.Start();
        _others.Add(other);
    }
}
