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

/// <summary>Generated specifications of identity detail commands agree with the reference evaluator.</summary>
/// <param name="fixture">The generated application fixture.</param>
public class when_executing_identity_detail_specifications(when_executing_identity_detail_specifications.context fixture) : IClassFixture<when_executing_identity_detail_specifications.context>
{
    [Fact] void should_fail_in_the_reference_only_for_the_wrong_expectation() => fixture.ReferenceFailures.ShouldContainOnly("ExpectingAnotherDepartment");

    [Fact] void should_build_without_warnings() => fixture.Warnings.ShouldBeEmpty();

    [Fact] void should_run_generated_specifications_for_every_case() => fixture.Results.Select(result => result.ClassName).Where(name => name.Contains("when_", StringComparison.Ordinal)).Distinct().Count().ShouldEqual(4);

    [Fact]
    void should_fail_only_the_wrong_expectation() =>
        fixture.Results.Where(result => result.Outcome != "Passed").Select(result => result.ClassName)
            .Distinct().Single().Contains("when_expecting_another_department", StringComparison.Ordinal).ShouldBeTrue();

    public class context : a_generated_application
    {
        const string Source = """
            identity
              department String from claim "department"
              floor Int from claim "floor"

            module Directory
              feature Registration
                slice StateChange RecordCaller
                  command RecordRequired
                    id String identifier
                    produces RequiredRecorded
                      for id
                      department = $identity.department
                  command RecordOptional
                    id String identifier
                    produces OptionalRecorded
                      for id
                      reference = id
                      floor = $identity.floor
                  event RequiredRecorded
                    department String
                  event OptionalRecorded
                    reference String
                    floor Int optional
                  specification AcceptingTheCallersDepartment
                    given caller
                      authenticated
                      claim "department" = "North"
                    when RecordRequired
                      id = "accepted"
                    then RequiredRecorded
                      department = "North"
                  specification AcceptingWithoutAnOptionalDetail
                    when RecordOptional
                      id = "optional"
                    then OptionalRecorded
                      reference = "optional"
                  specification RefusingWithoutARequiredDetail
                    given caller
                      authenticated
                    when RecordRequired
                      id = "refused"
                    then error "Identity detail 'department' is absent for this caller."
                  specification ExpectingAnotherDepartment
                    given caller
                      authenticated
                      claim "department" = "North"
                    when RecordRequired
                      id = "mismatch"
                    then RequiredRecorded
                      department = "South"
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
                Warnings = BuildWarnings(await Run("identity-build.log", "build", "InvoiceApp.csproj", "-c", "Debug", "-warnaserror", "--nologo"));
                await Run("identity-test.log", true, "test", "InvoiceApp.csproj", "-c", "Debug", "--no-build", "--no-restore", "--nologo", "--logger", "trx;LogFileName=identity.trx", "--results-directory", _evidence.FullName);
                Results = GeneratedTestResults.Read(XDocument.Load(Path.Combine(_evidence.FullName, "identity.trx")));
            }
            finally
            {
                Cleanup();
            }
        }
    }
}
#endif
