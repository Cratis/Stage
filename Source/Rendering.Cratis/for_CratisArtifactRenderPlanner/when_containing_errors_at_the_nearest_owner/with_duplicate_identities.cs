// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Reflection;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_containing_errors_at_the_nearest_owner;

public class with_duplicate_identities : a_register_project_render_request
{
    ArtifactRenderPlan _plan = null!;
    SemanticId _duplicate;

    void Establish()
    {
        var catalog = Compile(Corpus.SourceForms.Single(form => form.Name == "single")).Documents.IdentityCatalog;
        _request = _request with { IdentityCatalog = catalog };
        var @event = _registerProject.Events.Single();
        _duplicate = @event.Id;
        typeof(SemanticSlice).GetField("<Events>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(_registerProject, ImmutableArray.Create(@event, @event));
    }

    void Because() => _plan = _planner.Plan(_request);

    [Fact]
    void should_return_the_refusal_without_an_inventory_when_indexing_fails()
    {
        _plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Refused);
        _plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-ESM-012" && diagnostic.Artifact == _duplicate);
        _plan.Inventory.ShouldBeNull();
    }
}
