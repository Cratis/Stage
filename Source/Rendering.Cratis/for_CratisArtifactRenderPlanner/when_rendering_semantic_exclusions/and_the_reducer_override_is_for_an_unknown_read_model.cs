// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_semantic_exclusions;

public class and_the_reducer_override_is_for_an_unknown_read_model : given.a_persisted_reducer_override
{
    void Because() => _plan = PlanWith(PersistedOverride(SemanticId.Create(SemanticKind.ReadModel, "unknown-view")));

    [Fact]
    void should_refuse_the_override_even_if_its_previous_path_is_in_the_excluded_slice() =>
        Assert.Contains(_plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-REDUCER-001");
}
#endif
