// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSurfaceLedger;

public class when_classifying_caller_sourced_query_parts
{
    [Fact]
    public void should_still_refuse_a_caller_sourced_composite_key()
    {
        var model = invoice_model.Compile("""
            module Directory
              feature People
                slice StateView Profiles
                  readmodel ProfileRow
                    reader String key
                    team String key
                  query MyProfile => ProfileRow optional
                    by
                      reader String from $identity.id
                      team String
            """);
        var query = model.Application.Modules.Single().Features.Single().Slices.Single().Queries.Single();

        var plan = invoice_model.Plan(model);

        Assert.False(plan.CanPublishArtifacts);
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-047" && diagnostic.Artifact == query.Id);
    }
}
