// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance.given;
using Cratis.Stage.Contracts.Lifecycles;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance;

public class when_refusing_state_entry_bodies
{
    [Theory]
    [InlineData(conformance_surface.Host)]
    [InlineData(conformance_surface.Renderer)]
    public async Task should_name_the_state_entry_body_refusal(conformance_surface surface)
    {
        var vector = canonical_corpus_vectors.All.Single(vector => vector.Name == "EsmGoldenVectors.V53");
        var observation = await conformance_outcomes.Execute(surface, vector);

        Assert.Equal("refused", observation.Outcome);
        Assert.Contains(observation.Refusals, refusal => refusal.Code == LifecycleCodes.StateEntryBody);
    }
}
#endif
