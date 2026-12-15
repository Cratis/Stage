// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateViewArtifactRenderer;

public class when_generating_a_caller_sourced_query_proxy : a_generated_application
{
    protected override ArtifactRenderPlan CreatePlan() => invoice_model.Plan(invoice_model.Compile(when_executing_caller_sourced_queries.Source));

    [Fact]
    public async Task should_not_require_the_caller_key_and_should_run_the_generated_caller_specifications()
    {
        try
        {
            await Run("caller-key-proxy.log", "test", "InvoiceApp.csproj", "-warnaserror", "--nologo", "-p:CratisProxiesUseSourceFileAsOutputFile=false");
            foreach (var name in new[] { "MyProfile", "MyNamedProfile" })
            {
                var proxy = ReadGeneratedFile(Assert.Single(GeneratedFiles($"{name}.ts")));
                Assert.DoesNotContain("new ParameterDescriptor('reader',", proxy, StringComparison.Ordinal);
            }
        }
        finally
        {
            Cleanup();
        }
    }
}
#endif
