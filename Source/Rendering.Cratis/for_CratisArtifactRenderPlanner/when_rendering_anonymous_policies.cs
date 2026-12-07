// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Xunit;
using static Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_anonymous_policies_controls;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_rendering_anonymous_policies : Specification
{
    ExecutableSemanticModel _model = null!;
    ArtifactRenderPlan _plan = null!;

    void Establish() => _model = SemanticModelSerializer.Deserialize(AnonymousPoliciesCorpus.V31.EsmBytes.AsSpan());
    void Because() => _plan = invoice_model.Plan(_model);

    [Fact] void should_admit_the_corpus() => _plan.Success.ShouldBeTrue();
    [Fact] void should_remain_publishable() => _plan.CanPublishArtifacts.ShouldBeTrue();
    [Fact] void should_emit_the_authored_anyone_policy() => _plan.Artifacts.Count(artifact => artifact.RelativePath.EndsWith("/AnyonePolicy.cs", StringComparison.Ordinal)).ShouldEqual(1);

    [Fact]
    void should_explain_each_explicitly_anonymous_operation_once()
    {
        var operations = _model.Application.Modules.SelectMany(module => module.Features).SelectMany(feature => feature.Slices)
            .SelectMany(slice => slice.Commands.Select(command => command.Id).Concat(slice.Queries.Select(query => query.Id))).ToArray();
        var diagnostics = _plan.Diagnostics.Where(diagnostic => diagnostic.Code == "STAGE-ESM-060").ToArray();
        diagnostics.Length.ShouldEqual(operations.Length);
        foreach (var operation in operations)
        {
            var diagnostic = diagnostics.Single(diagnostic => diagnostic.Artifact == operation);
            diagnostic.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Information);
            diagnostic.Message.ShouldContain("explicitly anonymous (require anonymous): any caller may invoke it");
        }
    }

    [Fact]
    void should_not_report_explicit_anonymous_access_for_missing_authorization()
    {
        foreach (var slice in _model.Application.Modules.SelectMany(module => module.Features).SelectMany(feature => feature.Slices))
        {
            foreach (var command in slice.Commands) typeof(SemanticCommand).GetProperty(nameof(SemanticCommand.Authorization)).SetValue(command, null);
            foreach (var query in slice.Queries) typeof(SemanticKeyedQuery).GetProperty(nameof(SemanticKeyedQuery.Authorization)).SetValue(query, null);
        }
        invoice_model.Plan(_model).Diagnostics.ShouldNotContain(diagnostic => diagnostic.Code == "STAGE-ESM-060");
    }

    [Fact]
    void should_refuse_a_denial_expectation_on_an_anonymous_operation()
    {
        var specification = _model.Application.Modules.SelectMany(module => module.Features).SelectMany(feature => feature.Slices)
            .SelectMany(slice => slice.Specifications).First(specification => specification.When is not null);
        typeof(SemanticSpecification).GetProperty(nameof(SemanticSpecification.ThenDenied)).SetValue(specification, true);
        typeof(SemanticSpecification).GetProperty(nameof(SemanticSpecification.ThenEvents)).SetValue(specification, specification.ThenEvents.Clear());
        typeof(SemanticSpecification).GetProperty(nameof(SemanticSpecification.ThenReadModels)).SetValue(specification, specification.ThenReadModels.Clear());
        typeof(SemanticSpecification).GetProperty(nameof(SemanticSpecification.ThenQueries)).SetValue(specification, specification.ThenQueries.Clear());
        typeof(SemanticSpecification).GetProperty(nameof(SemanticSpecification.GivenCaller)).SetValue(specification, new SemanticCaller(true, [], []));
        var plan = invoice_model.Plan(_model);
        plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-ESM-011" && diagnostic.Artifact == specification.Id);
        plan.Artifacts.ShouldNotContain(artifact => artifact.Sources.Contains(specification.Id));
    }

    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31")]
    [InlineData("EsmGoldenVectors.V31")]
    public void should_preserve_the_authored_named_anonymous_declaration_and_operation_reference(string fixture)
    {
        var model = Model(fixture);
        var command = model.Application.Modules.Single().Features.Single().Slices.Single().Commands.Single();
        var files = Files(invoice_model.Plan(model));
        files.Count(file => file.RelativePath.EndsWith("/AnyonePolicy.cs", StringComparison.Ordinal)).ShouldEqual(1);
        var assembly = RenderedOutput.Load(files);
        var policy = model.Application.Policies.Single();

        Assert.IsType<SemanticAnonymousCondition>(policy.Condition);
        Assert.Equal(policy.Name, Assert.IsType<SemanticPolicyReference>(command.Authorization).Name);
        var named = Registrations(assembly).Single(registration => registration.PolicyType.Name == "AnyonePolicy");
        named.Name.Split('.')[^1].ShouldEqual(policy.Name);
        named.EvaluatesAnonymous.ShouldBeTrue();
        CommandPolicyName(assembly, "RegisterInterest").ShouldEqual(named.Name);
    }

    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31")]
    [InlineData("EsmGoldenVectors.V31")]
    public void should_preserve_the_same_anonymous_metadata_in_a_self_contained_slice(string fixture)
    {
        var model = Model(fixture);
        var slice = model.Application.Modules.Single().Features.Single().Slices.Single();
        var application = Files(invoice_model.Plan(model));
        var scoped = Files(invoice_model.Plan(model, new(ArtifactRenderScopeKind.Slice, slice.Id)));
        var declaration = application.Single(file => file.RelativePath.EndsWith("/AnyonePolicy.cs", StringComparison.Ordinal));
        scoped.Single(file => file.RelativePath == declaration.RelativePath).Content.ShouldEqual(declaration.Content);
        var registration = application.Single(file => file.RelativePath == "GeneratedPolicyRegistration.cs");
        var assembly = RenderedOutput.Load(scoped.Append(registration));

        Registrations(assembly).Single().EvaluatesAnonymous.ShouldBeTrue();
        CommandPolicyName(assembly, "RegisterInterest").ShouldEqual(CommandPolicyName(RenderedOutput.Load(application), "RegisterInterest"));
    }
}
