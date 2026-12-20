// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_semantic_exclusions;

public class and_the_reducer_override_for_an_excluded_read_model_is_added_after_realization : given.a_persisted_reducer_override
{
    ArtifactRenderInput _persisted = null!;

    void Establish() => _persisted = PersistedOverride(_excludedReadModel);

    void Because() => _plan = PlanWithConventionAfterRealization(_persisted);

    [Fact] void should_keep_rendering_without_removing_the_previous_reducer() => (_plan.Success, _plan.RequiredRemovals.IsEmpty).ShouldEqual((true, true));

    [Fact]
    void should_reemit_the_persisted_reducer_override_unchanged() => Text(_plan.Artifacts.Single(artifact => artifact.RelativePath == ReducerConventionInput.RelativePath))
        .ShouldEqual(Encoding.UTF8.GetString(_persisted.Bytes.AsSpan()));
}
#endif
