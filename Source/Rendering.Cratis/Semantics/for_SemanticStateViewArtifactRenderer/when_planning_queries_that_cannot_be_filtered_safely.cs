// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateViewArtifactRenderer;

public class when_planning_queries_that_cannot_be_filtered_safely : Specification
{
    ExecutableSemanticModel _fixedFilter = null!;
    ExecutableSemanticModel _membership = null!;
    ArtifactRenderPlan _fixedFilterPlan = null!;
    ArtifactRenderPlan _membershipPlan = null!;

    void Establish()
    {
        var v66 = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(66).Bytes.AsSpan());
        _fixedFilter = ExecutableSemanticModel.Create(v66.LanguageVersion, v66.SemanticVersion, new SemanticApplication(
            v66.Application.Id, "Filters", [], [], [v66.Application.Modules.Single(module => module.Name == "ProjectLists")]));
        _membership = SemanticModelSerializer.Deserialize(QueryMembershipFilterCorpus.V67.EsmBytes.AsSpan());
    }

    void Because()
    {
        _fixedFilterPlan = Plan(_fixedFilter);
        _membershipPlan = Plan(_membership);
    }

    [Fact] void should_admit_a_model_with_a_fixed_screen_filter() => _fixedFilterPlan.Success.ShouldBeTrue();

    [Fact]
    void should_keep_the_membership_endpoint_without_reading_unfiltered_rows()
    {
        var query = _membership.Application.Modules.Single().Features.Single().Slices.Single().Queries.Single();
        Assert.Equal(ArtifactRenderOutcome.Degraded, _membershipPlan.Outcome);
        Assert.True(_membershipPlan.CanPublishArtifacts);
        var degradation = Assert.Single(_membershipPlan.Degradations, item => item.Diagnostic.Artifact == query.Id);
        Assert.Equal("STAGE-DEGRADE-002", degradation.Diagnostic.Code);
        Assert.Contains("collection membership", degradation.Diagnostic.Message, StringComparison.Ordinal);
        var method = _membershipPlan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal))
            .SelectMany(artifact => CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(artifact.Bytes.AsSpan())).GetRoot()
                .DescendantNodes().OfType<MethodDeclarationSyntax>())
            .Single(method => method.Identifier.ValueText == query.Name);
        Assert.DoesNotContain(method.ParameterList.Parameters, parameter => parameter.Type?.ToString().Contains("IReadModels", StringComparison.Ordinal) == true);
        Assert.NotNull(method.Body);
        var statement = Assert.IsType<ThrowStatementSyntax>(Assert.Single(method.Body.Statements));
        var exception = Assert.IsType<ObjectCreationExpressionSyntax>(statement.Expression);
        Assert.EndsWith("NotSupportedException", exception.Type.ToString(), StringComparison.Ordinal);
        Assert.NotNull(exception.ArgumentList);
        Assert.Equal("STAGE-DEGRADE-002", Assert.IsType<LiteralExpressionSyntax>(Assert.Single(exception.ArgumentList.Arguments).Expression).Token.ValueText);
    }

    [Fact]
    void should_fail_strict_planning() => Assert.False(Plan(_membership, strict: true).Success);

    [Fact]
    void should_skip_specs_that_require_results_from_the_membership_endpoint()
    {
        var specifications = _membership.Application.Modules.Single().Features.Single().Slices.Single().Specifications;
        Assert.NotEmpty(specifications);
        Assert.Equal(specifications.Select(specification => specification.Id.ToString()).Order(StringComparer.Ordinal),
            _membershipPlan.Refusals.Where(refusal => refusal.Codes.Contains("STAGE-ESM-011"))
                .Select(refusal => refusal.Artifact.ToString()).Order(StringComparer.Ordinal));
    }

    [Fact]
    void should_not_add_an_exception_mapper_for_working_queries() =>
        Assert.DoesNotContain(_fixedFilterPlan.Artifacts, artifact => artifact.RelativePath.EndsWith("StageUnimplementedOperationResponseMapper.cs", StringComparison.Ordinal));

    static ArtifactRenderPlan Plan(ExecutableSemanticModel model, bool strict = false)
    {
        const string applicationName = "Filters";
        var application = ExecutableSemanticModel.Create(model.LanguageVersion, model.SemanticVersion, model.Application with { Name = applicationName });
        return new CratisArtifactRenderPlanner().Plan(new(
            application,
            SemanticExecutionPlan.Compile(application, []).Plan,
            CratisRendering.CreateProfile(applicationName, new(applicationName, applicationName) { Strict = strict }),
            new(ArtifactRenderScopeKind.Application, application.Application.Id)));
    }
}
