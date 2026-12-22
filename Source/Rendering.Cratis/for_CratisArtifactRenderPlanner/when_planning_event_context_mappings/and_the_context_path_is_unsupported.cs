// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_event_context_mappings;

public class and_the_context_path_is_unsupported : Specification
{
    ArtifactRenderPlan _plan = null!;
    ArtifactRenderPlan _strict = null!;
    ArtifactRenderPlan _required = null!;
    ArtifactRenderPlan _requiredStrict = null!;
    ArtifactRenderPlan _filtered = null!;
    ArtifactRenderPlan _filteredStrict = null!;
    ArtifactRenderPlan _decision = null!;

    void Because()
    {
        _plan = event_context_projection_model.Plan(Unsupported(event_context_projection_model.Plain));
        _strict = event_context_projection_model.Plan(Unsupported(event_context_projection_model.Plain), strict: true);
        var required = Unsupported(event_context_projection_model.RequiredNestedLeaf);
        _required = event_context_projection_model.Plan(required);
        _requiredStrict = event_context_projection_model.Plan(required, strict: true);
        var filtered = event_context_projection_model.FilteredByContext
            .Replace("correlation Uuid", "correlation String", StringComparison.Ordinal)
            .Replace("$eventContext.correlationId", "$eventContext.causedBy.name", StringComparison.Ordinal);
        _filtered = event_context_projection_model.Plan(filtered);
        _filteredStrict = event_context_projection_model.Plan(filtered, strict: true);
        _decision = event_context_projection_model.Plan(Unsupported(event_context_projection_model.ReadByACommand));
    }

    [Fact] void should_degrade_only_the_unsupported_path() => _plan.Diagnostics.Any(diagnostic => diagnostic.Code == ArtifactRenderDegradationCodes.UnsupportedConstruct).ShouldBeTrue();
    [Fact] void should_keep_supported_correlation() => event_context_projection_model.Source(_plan).ShouldContain("ToEventContextProperty(c => c.CorrelationId)");
    [Fact] void should_refuse_in_strict_mode() => _strict.Success.ShouldBeFalse();
    [Fact] void should_not_emit_an_arbitrary_context_member() => event_context_projection_model.Source(_plan).ShouldNotContain("c.CausedBy.Name");
    [Fact] void should_protect_command_decisions() => _decision.Success.ShouldBeFalse();

    [Fact]
    void should_omit_the_projection_instead_of_leaving_a_required_nested_leaf_unset() => AssertProjectionUnavailable(_required, _requiredStrict);

    [Fact]
    void should_throw_instead_of_returning_results_with_an_unsupported_filter()
    {
        AssertProjectionUnavailable(_filtered, _filteredStrict);
        var methods = _filtered.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal))
            .SelectMany(artifact => CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())).GetRoot().DescendantNodes())
            .OfType<MethodDeclarationSyntax>();
        var query = Assert.Single(methods, method => method.Identifier.ValueText == "Since");
        Assert.IsType<ThrowStatementSyntax>(Assert.Single(query.Body!.Statements));
    }

    static void AssertProjectionUnavailable(ArtifactRenderPlan plan, ArtifactRenderPlan strict)
    {
        var projection = when_degrading_an_unsupported_projection.AssertProjectionUnavailable(plan).Artifact;
        when_degrading_an_unsupported_projection.AssertProjectionOmitted(plan, projection);
        Assert.False(strict.Success);
        Assert.Contains(strict.Diagnostics, diagnostic => diagnostic.Artifact == projection && diagnostic is
            { Code: ArtifactRenderDegradationCodes.UnsupportedConstruct, Severity: ArtifactRenderDiagnosticSeverity.Error });
    }

    static string Unsupported(string source) => source
        .Replace("DateTime", "String", StringComparison.Ordinal)
        .Replace("$eventContext.occurred", "$eventContext.causedBy.name", StringComparison.Ordinal);
}
