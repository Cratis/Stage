// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Execution.for_BodyUnitCompiler;

public class when_compiling_a_handler_with_ordered_productions : Specification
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
                    hint "Produce both payloads"
                produces event OrderPlaced
                  for orderId
                  name String = name
                  label String = name
                produces event Noted
                  for orderId
        """;

    string _cacheDirectory = null!;
    LoadedSemanticModel _loaded = null!;
    BodyUnitEntry _entry = null!;

    void Establish()
    {
        _cacheDirectory = Directory.CreateTempSubdirectory("stage-handler-shape-spec-").FullName;
        var request = handler_model.Request("return (new OrderPlaced(context.Command.Name, context.Command.Name), new Noted());", Source);
        _loaded = new(request.Model, request.ExecutionPlan)
        {
            ImplementationRequirements = request.ImplementationRequirements,
            TypedContextDescriptors = request.TypedContextDescriptors,
            ImplementationContents = request.ImplementationContents
        };
    }

    void Because() => _entry = BodyUnitCompiler.Compile(_loaded, _cacheDirectory).Entries.Single();

    void Destroy() => Directory.Delete(_cacheDirectory, true);

    [Fact]
    void should_record_the_type_and_wire_property_ids_for_each_production_in_order()
    {
        Assert.True(_entry.Admitted, _entry.DiagnosticMessage);
        var slice = _loaded.Model.Application.Modules.Single().Features.Single().Slices.Single();
        var propertyIds = slice.Events.Single(@event => @event.Name == "OrderPlaced").Properties.Select(property => property.Id.ToString());
        var entryType = _entry.EntryType!;
        var eventNamespace = entryType[..entryType.LastIndexOf('.')];
        Assert.Collection(_entry.ProducedEvents,
            placed =>
            {
                placed.EventType.ShouldEqual($"{eventNamespace}.OrderPlaced");
                Assert.Equal(propertyIds, placed.PropertyIds.AsEnumerable());
            },
            noted =>
            {
                noted.EventType.ShouldEqual($"{eventNamespace}.Noted");
                Assert.Empty(noted.PropertyIds);
            });
    }

    [Fact]
    void should_refuse_to_invoke_a_handler_with_mismatched_production_metadata()
    {
        Assert.True(_entry.Admitted, _entry.DiagnosticMessage);
        var placed = _entry.ProducedEvents[0];
        var tampered = _entry with { ProducedEvents = _entry.ProducedEvents.SetItem(0, placed with { PropertyIds = [] }) };
        var result = BodyUnitInvoker.Evaluate(_cacheDirectory, tampered, new(_entry.RequirementId, []));
        result.Outcome.ShouldEqual("refused");
    }
}
#endif
