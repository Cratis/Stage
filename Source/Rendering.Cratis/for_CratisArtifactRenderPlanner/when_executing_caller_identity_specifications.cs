// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using System.Xml.Linq;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

/// <summary>Generated specifications of commands recording the caller's identity agree with the reference evaluator.</summary>
/// <param name="fixture">The generated application fixture.</param>
public class when_executing_caller_identity_specifications(when_executing_caller_identity_specifications.context fixture) : IClassFixture<when_executing_caller_identity_specifications.context>
{
    [Fact] void should_pass_in_the_reference() => fixture.ReferenceFailures.ShouldBeEmpty();

    [Fact] void should_build_without_warnings() => fixture.Warnings.ShouldBeEmpty();

    [Fact] void should_run_generated_specifications_for_every_case() => fixture.Results.Select(result => result.ClassName).Where(name => name.Contains("when_", StringComparison.Ordinal)).Distinct().Count().ShouldEqual(3);

    [Fact] void should_pass_every_generated_specification() => fixture.Results.Where(result => result.Outcome != "Passed").ShouldBeEmpty();

    public class context : a_generated_application
    {
        const string Source = """
            policy Requester
              require authenticated

            module Purchasing
              feature Requests
                slice StateChange RequestPurchase
                  command RequestPurchase
                    id String identifier
                    authorize Requester
                    produces PurchaseRequested
                      for id
                      requestedBy = $identity.id
                      requesterName = $identity.name
                      requesterUserName = $identity.userName
                  event PurchaseRequested
                    requestedBy String
                    requesterName String
                    requesterUserName String
                  specification RecordingTheRequester
                    given caller
                      authenticated
                    given identity
                      subject "subject-1"
                      name "Display Name"
                      userName "user-1"
                    when RequestPurchase
                      id = "request-1"
                    then PurchaseRequested
                      requestedBy = "subject-1"
                      requesterName = "Display Name"
                      requesterUserName = "user-1"
                  specification RecordingADeclaredSubject
                    given caller
                      authenticated
                      claim "sub" = "subject-2"
                    given identity
                      subject "subject-2"
                      name "Other Name"
                      userName "user-2"
                    when RequestPurchase
                      id = "request-2"
                    then PurchaseRequested
                      requestedBy = "subject-2"
                      requesterName = "Other Name"
                      requesterUserName = "user-2"
                  specification DenyingAnAnonymousRequester
                    given caller
                    when RequestPurchase
                      id = "request-3"
                    then denied
            """;

        public string[] ReferenceFailures { get; private set; } = [];
        public string Warnings { get; private set; } = null!;
        public ImmutableArray<GeneratedTestResult> Results { get; private set; }

        protected override bool DeferPlan => true;

        async Task Because()
        {
            var model = invoice_model.Compile(Source);
            var reference = SemanticExecutionPlan.Compile(model).Plan;
            ReferenceFailures = [.. model.Application.Modules.Single().Features.Single().Slices.Single().Specifications
                .Where(specification => !new SemanticSpecificationRunner().Run(reference, specification.Id).Passed)
                .Select(specification => specification.Name)];
            var plan = invoice_model.Plan(model);
            Assert.True(plan.Success && plan.Degradations.IsEmpty, string.Join('\n', plan.Diagnostics));
            try
            {
                RenderApplication(plan);
                Warnings = BuildWarnings(await Run("caller-build.log", "build", "InvoiceApp.csproj", "-c", "Debug", "-warnaserror", "--nologo"));
                await Run("caller-test.log", true, "test", "InvoiceApp.csproj", "-c", "Debug", "--no-build", "--no-restore", "--nologo", "--logger", "trx;LogFileName=caller.trx", "--results-directory", _evidence.FullName);
                Results = GeneratedTestResults.Read(XDocument.Load(Path.Combine(_evidence.FullName, "caller.trx")));
            }
            finally
            {
                Cleanup();
            }
        }
    }
}
#endif
