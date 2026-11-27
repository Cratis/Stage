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
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip;

public class when_executing_anonymous_policies
{
    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31", false)]
    [InlineData("AnonymousPoliciesCorpus.V31", true)]
    [InlineData("EsmGoldenVectors.V31", false)]
    [InlineData("EsmGoldenVectors.V31", true)]
    public Task should_accept_the_real_registration_through_the_arc_pipeline_and_append_its_exact_event(string fixture, bool authenticated) =>
        Run(fixture, authenticated, null, "Customer", allowed: true);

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
        Run(fixture, authenticated, control, "Customer", allowed: false);

    [Theory]
    [InlineData("AnonymousPoliciesCorpus.V31")]
    [InlineData("EsmGoldenVectors.V31")]
    public Task should_admit_the_protected_conjunct_only_for_its_authorized_caller(string fixture) =>
        Run(fixture, true, "protected", "Staff", allowed: true);

    static Task Run(string fixture, bool authenticated, string? control, string role, bool allowed)
    {
        var files = anonymous_policy_fixtures.Files(anonymous_policy_fixtures.Get(fixture));
        if (control is not null) files = anonymous_policy_fixtures.Control(files, control);
        var assembly = RenderedOutput.Load(files, clientOnly: true);
        var command = assembly.GetTypes().Single(type => type.Name == "RegisterInterest");
        return (Task)typeof(when_executing_anonymous_policies).GetMethod(nameof(Execute), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(command).Invoke(null, [assembly, authenticated, role, allowed])!;
    }

    static async Task Execute<TCommand>(Assembly assembly, bool authenticated, string role, bool allowed)
        where TCommand : class
    {
        // The exact authored fixtures both declare productId/email and emit InterestRegistered to productId.
        const string product = "product-1";
        const string email = "guest@example.test";
        var accessor = new CurrentPrincipalAccessor(new HttpRequestContextAccessor());
        var identity = authenticated
            ? new ClaimsIdentity(role == "Staff" ? [new Claim(ClaimTypes.Role, role)] : [], "spec")
            : new ClaimsIdentity();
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
