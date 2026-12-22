// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using System.Xml.Linq;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Lifecycles;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_executing_state_machine_specifications(when_executing_state_machine_specifications.context fixture) : IClassFixture<when_executing_state_machine_specifications.context>
{
    [Theory]
    [InlineData("Allowed", "when_allowed", true)]
    [InlineData("GuardDeclines", "when_guard_declines", true)]
    [InlineData("ActivatesInTheProjectedState", "when_activates_in_the_projected_state", true)]
    [InlineData("WrongState", "when_wrong_state", false)]
    void should_match_the_reference_verdict(string example, string generatedClass, bool passed)
    {
        var reference = Assert.Single(fixture.Reference, result => string.Equals(result.Name, example, StringComparison.Ordinal));
        var generated = Assert.Single(fixture.Generated, result => result.Matches(className: generatedClass));
        Assert.Equal(passed, reference.Passed);
        Assert.Equal(reference.Passed ? "Passed" : "Failed", generated.Outcome);
        if (!reference.Passed)
        {
            Assert.Contains(Assert.Single(reference.Failures), fixture.Failure, StringComparison.Ordinal);
        }
    }

    [Fact]
    void should_warn_for_the_uncovered_expectation_without_blocking_rendering()
    {
        Assert.True(fixture.SourcePlan.Success);
        var authored = Assert.Single(fixture.SourcePlan.Diagnostics, diagnostic => string.Equals(diagnostic.Code, LifecycleCodes.SpecificationNotRendered, StringComparison.Ordinal));
        var esm = Assert.Single(fixture.EsmPlan.Diagnostics, diagnostic => string.Equals(diagnostic.Code, LifecycleCodes.SpecificationNotRendered, StringComparison.Ordinal));
        Assert.Equal(ArtifactRenderDiagnosticSeverity.Warning, authored.Severity);
        var location = authored.Source;
        Assert.NotNull(location);
        Assert.Equal("Enrollment.play", Path.GetFileName(location.Path));
        var authoredLine = Array.FindIndex(context.Source.Split('\n'), line => line.Trim().StartsWith("then invokes", StringComparison.Ordinal)) + 1;
        Assert.Equal(authoredLine, location.Line);
        Assert.Null(esm.Source);
        Assert.DoesNotContain(fixture.Generated, result => result.Matches(className: "when_uncovered_effect"));
    }

    public class context : a_generated_application
    {
        internal const string Source = """
            module Enrollment
              feature Applications
                slice StateChange Register
                  command RegisterEnrollment
                    enrollmentId Uuid identifier
                    eligible Bool
                    produces EnrollmentRegistered
                      for enrollmentId
                      eligible = eligible
                  event EnrollmentRegistered
                    eligible Bool
                slice StateChange Accept
                  command AcceptEnrollment
                    enrollmentId Uuid identifier
                    produces EnrollmentAccepted
                      for enrollmentId
                  event EnrollmentAccepted
                slice StateChange Import
                  command ImportEnrollment
                    enrollmentId Uuid identifier
                    produces EnrollmentImported
                      for enrollmentId
                  event EnrollmentImported
                slice StateView Overview
                  readmodel EnrollmentStatus
                    enrollmentId Uuid key
                    status String
                    eligible Bool
                  projection EnrollmentProjection => EnrollmentStatus
                    no automap
                    from EnrollmentRegistered
                      status = "pending"
                      eligible = eligible
                    from EnrollmentAccepted
                      status = "accepted"
                    from EnrollmentImported
                      status = "accepted"
                      eligible = false

            statemachine EnrollmentLifecycle
              follows EnrollmentStatus
              state Pending initial
                on EnrollmentAccepted when eligible == true -> Accepted
                on EnrollmentImported when eligible == true -> Accepted
              state Accepted final

              specification Allowed
                given EnrollmentRegistered
                  for "9c858901-8a57-4791-81fe-4c455b099bc9"
                  eligible = true
                when append EnrollmentAccepted
                  for "9c858901-8a57-4791-81fe-4c455b099bc9"
                then is Accepted

              specification GuardDeclines
                given EnrollmentRegistered
                  for "9c858901-8a57-4791-81fe-4c455b099bc9"
                  eligible = false
                when append EnrollmentAccepted
                  for "9c858901-8a57-4791-81fe-4c455b099bc9"
                then is Pending

              specification ActivatesInTheProjectedState
                when append EnrollmentImported
                  for "9c858901-8a57-4791-81fe-4c455b099bc9"
                then is Accepted

              specification WrongState
                given EnrollmentRegistered
                  for "9c858901-8a57-4791-81fe-4c455b099bc9"
                  eligible = true
                when append EnrollmentAccepted
                  for "9c858901-8a57-4791-81fe-4c455b099bc9"
                then is Pending

              specification UncoveredEffect
                when append EnrollmentAccepted
                  for "9c858901-8a57-4791-81fe-4c455b099bc9"
                then invokes AcceptEnrollment
            """;

        public ArtifactRenderPlan SourcePlan { get; private set; } = null!;
        public ArtifactRenderPlan EsmPlan { get; private set; } = null!;
        public ImmutableArray<SemanticLifecycleSpecificationResult> Reference { get; private set; }
        public ImmutableArray<GeneratedTestResult> Generated { get; private set; }
        public string? Failure { get; private set; }
        protected override bool DeferPlan => true;

        async Task Because()
        {
            try
            {
                const string file = "Enrollment.play";
                const string project = "LifecycleApp";
                await File.WriteAllTextAsync(Path.Combine(_evidence.FullName, file), Source);
                var result = await SemanticModelLoader.LoadAsync(_evidence.FullName, [file], null, project);
                Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
                var loaded = result.Loaded!;
                var scope = new ArtifactRenderScope(ArtifactRenderScopeKind.Application, loaded.Model.Application.Id);
                var options = new CratisRenderingOptions(project, project);
                SourcePlan = CratisRendering.Plan(loaded, scope, options);
                EsmPlan = CratisRendering.Plan(loaded.Model, loaded.Plan, scope, options);
                Reference = SemanticLifecycleRunner.RunAll(loaded.Model);
                RenderApplication(SourcePlan);
                await Run("debug-build.log", "build", $"{project}.csproj", "-c", "Debug", "-warnaserror", "--nologo");
                await Run("debug-test.log", true, "test", $"{project}.csproj", "-c", "Debug", "--no-build", "--no-restore", "--nologo", "--filter", "FullyQualifiedName~Lifecycles.Specifications", "--logger", "trx;LogFileName=lifecycle.trx", "--results-directory", _evidence.FullName);
                var report = XDocument.Load(Path.Combine(_evidence.FullName, "lifecycle.trx"));
                Generated = GeneratedTestResults.Read(report);
                XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
                Failure = report.Descendants(ns + "ErrorInfo").SingleOrDefault()?.Element(ns + "Message")?.Value;
            }
            finally
            {
                Cleanup();
            }
        }
    }
}
#endif
