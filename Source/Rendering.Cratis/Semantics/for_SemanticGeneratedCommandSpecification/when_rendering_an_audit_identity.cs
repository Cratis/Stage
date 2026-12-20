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
        concept EntryId : String
        policy Clerks
          require role "Clerk"
        module Registry
          feature Registration
            slice StateChange Register
              command Register
                authorize Clerks
                id String identifier
                produces Registered
                  for id
              event Registered
              specification Registers
                given caller
                  authenticated
                  id "authorization-subject"
                  role "Clerk"
                given identity
                  subject "audit-subject"
                  name "Audit Clerk"
                when Register id = "entry"
                then Registered
                  for "entry"
                then readmodel Entry
                  id = "entry"
                  actor = "audit-subject:Audit Clerk:"
                then query EntryById
                  arguments
                    id = "entry"
                  result
                    id = "entry"
                    actor = "audit-subject:Audit Clerk:"
                then query ProtectedEntryById
                  arguments
                    id = "entry"
                  result
                    id = "entry"
                    actor = "audit-subject:Audit Clerk:"
            slice StateView Entries
              readmodel Entry
                id String key
                actor String
              query EntryById => Entry optional
                by id String
              query ProtectedEntryById => Entry optional
                by id String
                authorize Clerks
              projection Entries => Entry
                no automap
                from Registered
                  id = $eventSourceId
                  actor = `${$causedBy.subject}:${$causedBy.name}:${$causedBy.userName}`
        """;

    const string AppendProbe = """
        #if DEBUG
        using System.Reflection;
        using Cratis.Arc.Chronicle.Testing.Commands;
        using Cratis.Arc.Testing.Commands;
        using Cratis.Chronicle.Identities;
        using Invoices.Registry.Registration.Register;
        using Xunit;
        using Generated = Invoices.Registry.Registration.Register.when_registers.when_registers;

        namespace Invoices.Probes;

        public class when_checking_the_command_append
        {
            [Fact]
            public async Task should_authorize_the_caller_but_attribute_the_append_to_the_audit_actor()
            {
                using var specification = new Generated();
                try
                {
                    await specification.InitializeAsync();
                    var field = typeof(Generated).GetField("_scenario", BindingFlags.Instance | BindingFlags.NonPublic);
                    var scenario = Assert.IsType<CommandScenario<Register>>(field!.GetValue(specification));
                    var append = Assert.Single(scenario.AppendedEvents);
                    Assert.True(append.Result.IsSuccess);
                    Assert.Equal(new Identity("audit-subject", "Audit Clerk"), append.Event.Context.CausedBy);
                }
                finally
                {
                    await specification.DisposeAsync();
                }
            }
        }
        #endif
        """;

    protected override bool DeferPlan => true;

    [Fact]
    public async Task should_append_and_project_the_authored_audit_identity()
    {
        var model = invoice_model.Compile(Source);
        Assert.Equal(SemanticVersion.V85, model.SemanticVersion);
        var plan = invoice_model.Plan(model);
        Assert.True(plan.Success, string.Join('\n', plan.Diagnostics));
        try
        {
            RenderApplication(plan);
            AddGeneratedSpecification("AuditAppendProbe.cs", AppendProbe);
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
