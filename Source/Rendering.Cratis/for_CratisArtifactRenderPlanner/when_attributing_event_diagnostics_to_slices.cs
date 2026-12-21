// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_attributing_event_diagnostics_to_slices : Specification
{
    ArtifactRenderPlan _plan = null!;
    SemanticEventContract _foreign = null!;
    SemanticSlice _declaring = null!;
    SemanticSlice[] _releasing = null!;

    void Establish()
    {
        var original = SemanticModelSerializer.Deserialize(PublicEventsCorpus.V9.EsmBytes.AsSpan());
        var module = original.Application.Modules.Single();
        var feature = module.Features.Single();
        _foreign = feature.Slices.SelectMany(slice => slice.Events).Single(@event => @event.Origin is not null);
        _declaring = feature.Slices.Single(slice => slice.Events.Any(@event => @event.Id == _foreign.Id));
        var target = feature.Slices.Single(slice => slice.Name == "PackOrder").Events.Single();
        _releasing = [.. feature.Slices.Where(slice => slice.Id != _declaring.Id && slice.Direction != SemanticTranslationDirection.Outbound).Take(2)];
        SemanticConstraint Constraint(string name) => new(name, SemanticConstraintKind.UniquePropertyValue, SemanticConstraintScope.EventSequence, [new(target.Id, [target.Properties.Single(property => property.Name == "carrier").Id])], [_foreign.Id], false, null);
        var application = original.Application with
        {
            Modules = [module with { Features = [feature with
            {
                Slices = [.. feature.Slices.Select(slice => _releasing.Any(releasing => releasing.Id == slice.Id) ? slice with { Constraints = [Constraint($"Releases{slice.Name}")] } : slice)]
            }] }]
        };
        var model = ExecutableSemanticModel.Create(original.LanguageVersion, original.SemanticVersion, application);
        _plan = CratisRendering.Plan(model, SemanticExecutionPlan.Compile(model).Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("Contracts", "Contracts"));
    }

    [Fact]
    void should_attribute_the_event_to_every_slice_that_references_it() =>
        _plan.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-ESM-033" && diagnostic.Artifact == _foreign.Id).ReferencingSlices
            .ShouldContainOnly([_declaring.Id, .. _releasing.Select(slice => slice.Id)]);

    [Fact]
    void should_leave_diagnostics_that_are_not_about_an_event_unattributed() =>
        _plan.Diagnostics.Where(diagnostic => diagnostic.Artifact != _foreign.Id && !_plan.Diagnostics.Any(other => other.Artifact == diagnostic.Artifact && other.ReferencingSlices.Length > 0))
            .ShouldEachConformTo(diagnostic => diagnostic.ReferencingSlices.IsEmpty);
}
