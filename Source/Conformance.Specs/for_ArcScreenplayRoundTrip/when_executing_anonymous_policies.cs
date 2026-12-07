// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using System.Security.Claims;
using Cratis.Arc.Authorization;
using Cratis.Arc.Chronicle.Testing.Commands;
using Cratis.Arc.Http;
using Cratis.Arc.Testing.Commands;
using Cratis.Chronicle.Testing.Events;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Specifications;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip;

public class when_executing_anonymous_policies
{
    const string WithDeclaredReads = """
        policy Anyone
          reads ProductInterest as interest by productId
          require anonymous
        module Catalog
          feature Browsing
            slice StateChange RegisterInterest
              command RegisterInterest
                authorize Anyone
                productId String identifier
                email String
                produces InterestRegistered
                  for productId
                  productId = productId
                  email = email
              event InterestRegistered
                productId String
                email String
              specification GuestCanRegister
                when RegisterInterest
                  productId = "product-1"
                  email = "guest@example.test"
                then InterestRegistered
                  for "product-1"
                  productId = "product-1"
                  email = "guest@example.test"
              specification AuthenticatedCallerCanRegister
                given caller
                  authenticated
                when RegisterInterest
                  productId = "product-1"
                  email = "guest@example.test"
                then InterestRegistered
                  for "product-1"
                  productId = "product-1"
                  email = "guest@example.test"
            slice StateView Interest
              readmodel ProductInterest
                productId String key
              projection ProductInterestProjection => ProductInterest
                from InterestRegistered key productId
                  productId = productId
        """;

    static readonly Lazy<(SemanticExecutionPlan Execution, RenderedFile[] Files)> _withReads = new(RenderPolicyWithReads);

    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31", false)]
    [InlineData("AnonymousPoliciesCorpus.V31", true)]
    [InlineData("EsmGoldenVectors.V31", false)]
    [InlineData("EsmGoldenVectors.V31", true)]
    public Task should_accept_the_real_registration_through_the_arc_pipeline_and_append_its_exact_event(string fixture, bool authenticated) =>
        RunFiles(anonymous_policy_fixtures.Files(anonymous_policy_fixtures.Get(fixture)), Identity(authenticated), allowed: true);

    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31", false, "missing")]
    [InlineData("AnonymousPoliciesCorpus.V31", true, "missing")]
    [InlineData("EsmGoldenVectors.V31", false, "missing")]
    [InlineData("EsmGoldenVectors.V31", true, "missing")]
    [InlineData("AnonymousPoliciesCorpus.V31", false, "protected")]
    [InlineData("AnonymousPoliciesCorpus.V31", true, "protected")]
    [InlineData("EsmGoldenVectors.V31", false, "protected")]
    [InlineData("EsmGoldenVectors.V31", true, "protected")]
    public Task should_not_open_a_missing_policy_or_a_protected_conjunct(string fixture, bool authenticated, string control) =>
        RunFiles(Control(anonymous_policy_fixtures.Get(fixture), control), Identity(authenticated), allowed: false);

    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31")]
    [InlineData("EsmGoldenVectors.V31")]
    public Task should_admit_the_protected_conjunct_only_for_its_authorized_caller(string fixture) =>
        RunFiles(Control(anonymous_policy_fixtures.Get(fixture), "protected"), Identity(authenticated: true, staff: true), allowed: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task should_match_the_reference_and_stage_without_recorded_state(bool authenticated)
    {
        var (execution, files) = _withReads.Value;
        var specification = execution.Specifications.Values.Single(specification => (specification.GivenCaller?.Authenticated ?? false) == authenticated);
        new SemanticSpecificationRunner().Run(execution, specification.Id).Passed.ShouldBeTrue();
        var stage = await new SemanticSpecificationExecutor().Run(execution, new([specification.Id]), new());
        stage.Results.Single().Outcome.ShouldEqual(SemanticSpecificationOutcome.Passed);

        await RunFiles(files, Identity(authenticated), allowed: true);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public Task should_keep_the_protected_conjunct_required_when_the_anonymous_policy_declares_reads(bool authenticated, bool staff, bool allowed) =>
        RunFiles(anonymous_policy_fixtures.Control(_withReads.Value.Files, "protected"), Identity(authenticated, staff), allowed);

    static (SemanticExecutionPlan Execution, RenderedFile[] Files) RenderPolicyWithReads()
    {
        const string name = "AnonymousWithReads";
        var model = anonymous_policy_fixtures.Recompile(name, WithDeclaredReads);
        var execution = SemanticExecutionPlan.Compile(model).Plan!;
        var plan = CratisRendering.Plan(model, execution, new(ArtifactRenderScopeKind.Application, model.Application.Id), new(name, name));
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        return (execution, anonymous_policy_fixtures.Files(new(name, model, plan)));
    }

    static RenderedFile[] Control(round_trip_fixture fixture, string control) =>
        anonymous_policy_fixtures.Control(anonymous_policy_fixtures.Files(fixture), control);

    static ClaimsIdentity Identity(bool authenticated, bool staff = false) => authenticated
        ? new ClaimsIdentity(staff ? [new Claim(ClaimTypes.Role, "Staff")] : [], "spec")
        : new ClaimsIdentity();

    static Task RunFiles(RenderedFile[] files, ClaimsIdentity identity, bool allowed)
    {
        var assembly = RenderedOutput.Load(files, clientOnly: true);
        var command = assembly.GetTypes().Single(type => type.Name == "RegisterInterest");
        return (Task)typeof(when_executing_anonymous_policies).GetMethod(nameof(Execute), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(command).Invoke(null, [assembly, identity, allowed])!;
    }

    static async Task Execute<TCommand>(Assembly assembly, ClaimsIdentity identity, bool allowed)
        where TCommand : class
    {
        // The authored fixtures declare productId/email and emit InterestRegistered to productId.
        const string product = "product-1";
        const string email = "guest@example.test";
        var accessor = new CurrentPrincipalAccessor(new HttpRequestContextAccessor());
        using var scope = accessor.BeginScope(new ClaimsPrincipal(identity));
        var defaults = anonymous_policy_fixtures.DefaultsFor(assembly);
        using var store = (EventStoreForTesting)defaults.EventStore;
        await using var scenario = new CommandScenario<TCommand>();
        using var appendSubscription = anonymous_policy_fixtures.Configure(scenario, assembly, defaults);
        anonymous_policy_fixtures.Register(assembly, scenario.Services);
        scenario.Services.AddSingleton<ICurrentPrincipalAccessor>(accessor);
        var result = await scenario.Execute((TCommand)Create(typeof(TCommand), product, email));
        Assert.False(result.HasExceptions, string.Join("; ", result.ExceptionMessages));
        result.IsAuthorized.ShouldEqual(allowed);
        result.IsSuccess.ShouldEqual(allowed);
        if (!allowed)
        {
            scenario.AppendedEvents.ShouldBeEmpty();
            return;
        }

        var eventType = assembly.GetTypes().Single(type => type.Name == "InterestRegistered");
        var expected = Create(eventType, product, email);
        await scenario.ShouldHaveAppendedEventsInOrder(expected);
        scenario.AppendedEvents.Single().Event.Context.EventSourceId.Value.ShouldEqual(product);
    }

    static object Create(Type type, string product, string email)
    {
        // Corpus event declaration order differs from the golden vector. Bind real members, not positional lookalikes.
        var constructor = type.GetConstructors().Single(constructor => constructor.GetParameters().Length == 2);
        return constructor.Invoke([.. constructor.GetParameters().Select(parameter => parameter.Name?.ToUpperInvariant() switch
        {
            "PRODUCTID" => product,
            "EMAIL" => email,
            _ => throw new InvalidOperationException($"Unexpected authored member {parameter.Name} on {type.Name}.")
        }).Cast<object>()]);
    }
}
#endif
