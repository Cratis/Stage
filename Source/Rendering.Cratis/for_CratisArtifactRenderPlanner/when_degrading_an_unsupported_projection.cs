// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_degrading_an_unsupported_projection : Specification
{
    const string Unsupported = event_context_projection_model.KeyedByContext;
    const string SupportedSlice = """

            slice StateView Healthy
              event HealthyRecorded
                title String
              readmodel HealthyRow
                title String key
              projection HealthyProjection => HealthyRow
                from HealthyRecorded
                  key title
                  title = title
              query AllHealthyRows => HealthyRow[]
        """;
    const string ProducingCommand = """

            slice StateChange RecordContext
              command Record
                correlation Uuid identifier
                produces ContextRecorded
                  for correlation
                  correlation = correlation
        """;
    const string SpecificationSource = """

              specification ObserveTotal
                given ContextRecorded
                  for "3fa85f64-5717-4562-b3fc-2c963f66afa6"
                  correlation = "3fa85f64-5717-4562-b3fc-2c963f66afa6"
                then readmodel ContextTotal
                  correlation = "3fa85f64-5717-4562-b3fc-2c963f66afa6"
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void should_only_degrade_beside_a_supported_slice_when_not_strict(bool strict)
    {
        var plan = event_context_projection_model.Plan(Unsupported + SupportedSlice, strict);
        Assert.Contains(plan.Diagnostics, diagnostic =>
            diagnostic.Code == ArtifactRenderDegradationCodes.UnsupportedConstruct &&
            diagnostic.Message.Contains("STAGE-ESM-017", StringComparison.Ordinal));
        if (strict)
        {
            Assert.False(plan.Success);
            return;
        }

        Assert.Equal(ArtifactRenderOutcome.Degraded, plan.Outcome);
        Assert.True(plan.CanPublishArtifacts);
        var declarations = plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal))
            .SelectMany(artifact => CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())).GetRoot().DescendantNodes())
            .OfType<TypeDeclarationSyntax>().ToArray();
        Assert.DoesNotContain(declarations, type => type.Identifier.ValueText == "ContextProjection");
        var model = Assert.Single(declarations, type => type.Identifier.ValueText == "ContextTotal");
        var query = Assert.Single(model.Members.OfType<MethodDeclarationSyntax>(), method => method.Identifier.ValueText == "ByCorrelation");
        Assert.IsType<ThrowStatementSyntax>(Assert.Single(query.Body!.Statements));
        Assert.Contains(declarations, type => type.Identifier.ValueText == "HealthyProjection");
    }

    [Fact]
    public void should_skip_a_specification_expecting_the_read_model()
    {
        var plan = event_context_projection_model.Plan(Unsupported + SpecificationSource + ProducingCommand);
        Assert.Equal(ArtifactRenderOutcome.Degraded, plan.Outcome);
        Assert.True(plan.CanPublishArtifacts);
        var refusal = Assert.Single(plan.Refusals);
        Assert.Contains("STAGE-ESM-011", refusal.Codes);
        Assert.DoesNotContain(plan.Artifacts.SelectMany(artifact => artifact.Sources), source => source == refusal.Artifact);
    }

    [Fact]
    public void should_refuse_degradation_when_read_by_a_command() => AssertProjectionRefused(event_context_projection_model.Plan(
        event_context_projection_model.ReadByACommand
            .Replace("seen DateTime optional", "seen String optional", StringComparison.Ordinal)
            .Replace("$eventContext.occurred", "$eventContext.causedBy.name", StringComparison.Ordinal)));

    [Fact]
    public void should_refuse_degradation_with_an_attached_body_elsewhere_in_the_application()
    {
        var plan = handler_model.Plan(handler_model.Request(source: Unsupported + "\n" + handler_model.Source, retainIdentities: true));
        AssertProjectionRefused(plan);
    }

    internal static void AssertProjectionOmitted(ArtifactRenderPlan plan, SemanticId projection)
    {
        Assert.Equal(ArtifactRenderOutcome.Degraded, plan.Outcome);
        var warning = Assert.Single(plan.Diagnostics, diagnostic => diagnostic.Artifact == projection && diagnostic is
            { Code: ArtifactRenderDegradationCodes.UnsupportedConstruct, Severity: ArtifactRenderDiagnosticSeverity.Warning } &&
            diagnostic.Message.Contains("STAGE-ESM-017", StringComparison.Ordinal));
        Assert.Contains(plan.Degradations, gap => gap.Diagnostic == warning);
        Assert.DoesNotContain(plan.Artifacts.SelectMany(artifact => artifact.Sources), source => source == projection);
    }

    internal static ArtifactRenderDiagnostic AssertProjectionUnavailable(ArtifactRenderPlan plan, string originalCode = "STAGE-ESM-017")
    {
        var diagnostic = Assert.Single(plan.Diagnostics, diagnostic =>
            (diagnostic.Code == originalCode && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error) ||
            (diagnostic.Code == ArtifactRenderDegradationCodes.UnsupportedConstruct &&
                diagnostic.Message.StartsWith("Projection ", StringComparison.Ordinal) && diagnostic.Message.Contains(originalCode, StringComparison.Ordinal)));
        Assert.DoesNotContain(plan.Artifacts.SelectMany(artifact => artifact.Sources), source => source == diagnostic.Artifact);
        return diagnostic;
    }

    static void AssertProjectionRefused(ArtifactRenderPlan plan)
    {
        Assert.False(plan.Success);
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-017" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
        Assert.DoesNotContain(plan.Diagnostics, diagnostic => diagnostic.Code == ArtifactRenderDegradationCodes.UnsupportedConstruct);
    }
}
