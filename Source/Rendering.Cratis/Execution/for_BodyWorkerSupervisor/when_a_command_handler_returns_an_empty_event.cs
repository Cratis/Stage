// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Execution.for_BodyWorkerSupervisor;

/// <summary>Stage#891 S5: a declared event without properties is a valid handler result and serializes as an empty composite.</summary>
public class when_a_command_handler_returns_an_empty_event : Specification
{
    const string Source = """
        module Orders
          feature Ordering
            slice StateChange Place
              command PlaceOrder
                orderId Uuid identifier
                name String
                handler
                  implementation
                    hint "Normalize the name"
                produces event Noted
                  for orderId
        """;

    given.a_real_worker _fixture;
    LoadedSemanticModel _loaded;
    BodyUnitEntry _entry;
    BodyEvaluation _result;

    void Establish()
    {
        _fixture = new();
        (_loaded, _entry) = when_executing_command_handlers.Compile(_fixture, "return new Noted();", Source);
    }

    async Task Because()
    {
        await using var worker = when_executing_command_handlers.Create(_fixture, _loaded, _entry);
        _result = await worker.HandleAsync(when_executing_command_handlers.Request(_loaded, _entry, "ada"));
    }

    void Destroy() => _fixture.Dispose();

    [Fact]
    void should_round_trip_the_empty_composite()
    {
        Assert.True(_result.Outcome == "produced", _result.Diagnostic);
        var events = (SemanticArrayValue)SemanticValueWire.Read(_result.Value!.Value);
        ((SemanticCompositeValue)events.Values.Single()).Properties.ShouldBeEmpty();
    }
}
#endif
