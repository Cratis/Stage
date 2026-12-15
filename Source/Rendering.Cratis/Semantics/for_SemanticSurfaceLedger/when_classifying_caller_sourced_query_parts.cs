// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSurfaceLedger;

public class when_classifying_caller_sourced_query_parts
{
    [Theory]
    [InlineData("identity.id")]
    [InlineData("identity.userName")]
    public void should_refuse_the_caller_sourced_argument(string source)
    {
        var model = Model($" from ${source}");
        var query = model.Application.Modules.Single().Features.Single().Slices.Single().Queries.Single();

        var plan = invoice_model.Plan(model);

        Assert.False(plan.CanPublishArtifacts);
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-094" &&
            diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Artifact == query.Id);
    }

    [Fact]
    public void should_still_render_an_older_query_without_a_caller_source()
    {
        var model = Model(string.Empty);
        Assert.True(model.SemanticVersion.Major < SemanticVersion.V83.Major);

        var plan = invoice_model.Plan(model);

        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics));
    }

    static ExecutableSemanticModel Model(string source) => invoice_model.Compile($$"""
        module Directory
          feature People
            slice StateView Profiles
              readmodel ProfileRow
                reader String key
              query MyProfile => ProfileRow?
                by reader String{{source}}
        """);
}
