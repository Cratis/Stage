// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticGeneratedCommandSpecification;

[PerFactSpecificationLifecycle]
public class when_rendering_an_audit_identity : a_generated_application
{
    const string Source = """
        module Registry
          feature Registration
            slice StateChange Register
              command Register
                id String identifier
                produces Registered
                  for id
              event Registered
              specification Registers
                given identity
                  subject "audit-subject"
                  name "Audit Clerk"
                when Register id = "entry"
                then Registered
                  for "entry"
                then readmodel Entry
                  id = "entry"
                  actor = "audit-subject:Audit Clerk:"
            slice StateView Entries
              readmodel Entry
                id String key
                actor String
              projection Entries => Entry
                no automap
                from Registered
                  id = $eventSourceId
                  actor = `${$causedBy.subject}:${$causedBy.name}:${$causedBy.userName}`
        """;

    protected override bool DeferPlan => true;

    [Fact]
    public async Task should_project_the_audit_identity_of_the_command_under_test()
    {
        var model = invoice_model.Compile(Source);
        Assert.Equal(SemanticVersion.V85, model.SemanticVersion);
        var plan = invoice_model.Plan(model);
        Assert.True(plan.Success, string.Join('\n', plan.Diagnostics));
        try
        {
            RenderApplication(plan);
            var build = await Run("audit-identity-build.log", "build", "InvoiceApp.csproj", "-c", "Debug", "-warnaserror", "--nologo");
            Assert.Equal(string.Empty, BuildWarnings(build));
            var tests = await Run("audit-identity-test.log", "test", "InvoiceApp.csproj", "-c", "Debug", "--no-build", "--no-restore", "--nologo");
            Assert.Contains("Passed!", tests, StringComparison.Ordinal);
            Assert.DoesNotContain("Failed!", tests, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup();
        }
    }
}
#endif
