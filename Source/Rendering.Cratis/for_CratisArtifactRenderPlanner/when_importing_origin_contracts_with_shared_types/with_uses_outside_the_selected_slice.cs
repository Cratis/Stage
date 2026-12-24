// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_shared_types;

public class with_uses_outside_the_selected_slice : given.origin_contract_imports
{
    OriginContractsManifest _manifest = null!;
    (string Construct, LoadedSemanticModel Loaded, SemanticId Affected)[] _inputs = null!;
    (string Construct, SemanticId Affected, ArtifactRenderPlan Plan)[] _results = null!;

    async Task Establish()
    {
        var (origin, consumer) = DeliveryManifest();
        _manifest = origin;
        var unrelated = await when_rendering_a_pure_reducer.Load(when_rendering_a_pure_reducer.Source);
        string[] constructs = ["command", "read model", "reducer"];
        _inputs = [.. constructs.Select(construct => CreateCase(consumer, unrelated.Model.Application, construct))];
    }

    void Because() => _results = [.. _inputs.Select(item => (item.Construct, item.Affected, PlanSelected(_manifest, item.Loaded)))];

    [Fact] void should_emit_no_artifacts() => _results.Where(item => !item.Plan.Artifacts.IsEmpty).Select(item => item.Construct).ShouldBeEmpty();
    [Fact]
    void should_report_one_import_refusal_for_each_affected_artifact() =>
        _results.Where(item => !item.Plan.Diagnostics.Where(diagnostic => diagnostic.Code == "STAGE-IMPORT-001")
            .Select(diagnostic => diagnostic.Artifact).SequenceEqual([item.Affected])).Select(item => item.Construct).ShouldBeEmpty();

    (string Construct, LoadedSemanticModel Loaded, SemanticId Affected) CreateCase(ExecutableSemanticModel consumer, SemanticApplication unrelated, string construct)
    {
        var foreign = ForeignEvent(consumer);
        var carrier = foreign.Properties.Single(property => property.Name == "carrier");
        var delivery = foreign.Properties.Single(property => property.Name == "delivery");
        var collection = NewProperty(delivery with { Type = delivery.Type with { IsCollection = true } });
        var slices = unrelated.Modules.Single().Features.Single().Slices;
        var affected = construct switch
        {
            "command" => slices.SelectMany(slice => slice.Commands).Single().Id,
            "read model" => slices.SelectMany(slice => slice.ReadModels).Single().Id,
            _ => foreign.Id
        };
        var changed = TransformSlices(unrelated, slice => construct switch
        {
            "command" => slice with { Commands = [.. slice.Commands.Select(command => command with { Properties = command.Properties.Add(NewProperty(carrier)) })] },
            "read model" => slice with { ReadModels = [.. slice.ReadModels.Select(model => model with { Properties = model.Properties.Add(collection) })] },
            _ => slice with
            {
                Reducers = [.. slice.Reducers.Select(reducer => reducer with
                {
                    Transitions = [.. reducer.Transitions.Select(transition => transition with { EventContract = foreign.Id })]
                })]
            }
        });
        var model = ExecutableSemanticModel.Create(consumer.LanguageVersion, consumer.SemanticVersion, consumer.Application with
        {
            Modules = [.. consumer.Application.Modules, .. changed.Modules]
        });
        return (construct, new(model, SemanticExecutionPlan.Compile(model).Plan), affected);
    }

    static SemanticProperty NewProperty(SemanticProperty property) =>
        property with { Id = SemanticId.Create(SemanticKind.Property, $"unrelated-{property.Name}") };
}
#endif
