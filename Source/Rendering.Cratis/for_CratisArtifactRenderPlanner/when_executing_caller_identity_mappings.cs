// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Cratis.Arc.Authorization;
using Cratis.Arc.Chronicle.Testing.Commands;
using Cratis.Arc.Commands;
using Cratis.Arc.Http;
using Cratis.Arc.Testing.Commands;
using Cratis.Chronicle;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.EventSequences;
using Cratis.Chronicle.Testing;
using Cratis.Chronicle.Testing.Events;
using Cratis.Chronicle.Transactions;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Types;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using ChronicleDefaults = Cratis.Chronicle.Testing.Defaults;
using ModelBoundCommandHandlerProvider = Cratis.Arc.Commands.ModelBound.CommandHandlerProvider;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_executing_caller_identity_mappings
{
    const string Source = """
        concept PrincipalName : String
        concept RequesterId : Uuid

        module Directory
          feature Registration
            slice StateChange RecordCaller
              command RecordCaller
                id String identifier
                requestedBy String
                produces CallerRecorded
                  for id
                  identityId = $identity.id
                  contextId = $context.identity.id
                  causedById = $context.causedBy.subject
                  identityName = $identity.name
                  contextName = $context.identity.name
                  causedByName = $context.causedBy.name
                  identityUserName = $identity.userName
                  contextUserName = $context.identity.userName
                  causedByUserName = $context.causedBy.userName
              command RecordConcepts
                id String identifier
                produces NameRecorded
                  for id
                  name = $identity.name
                produces RequesterRecorded
                  for id
                  requester = $identity.id
              command RecordConditionally
                id String identifier
                track Bool
                produces NameRecorded
                  for id
                  name = $identity.name
                produces when track == true
                  RequesterRecorded
                    for id
                    requester = $identity.id
              event CallerRecorded
                identityId String
                contextId String
                causedById String
                identityName String
                contextName String
                causedByName String
                identityUserName String
                contextUserName String
                causedByUserName String
              event NameRecorded
                name PrincipalName
              event RequesterRecorded
                requester RequesterId
        """;

    const string Requester = "3fa85f64-5717-4562-b3fc-2c963f66afa6";

    static readonly string[] _eventTypes = ["CallerRecorded", "NameRecorded", "RequesterRecorded"];

    static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    static readonly Lazy<Assembly> _application = new(() =>
    {
        var plan = invoice_model.Plan(invoice_model.Compile(Source));
        Assert.True(plan.Success && plan.Degradations.IsEmpty, string.Join(Environment.NewLine, plan.Diagnostics));
        var files = plan.Artifacts
            .Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && !artifact.RelativePath.EndsWith("Program.cs", StringComparison.Ordinal))
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())));
        return RenderedOutput.Load(files, clientOnly: true);
    });

    [Theory]
    [InlineData("identityId", "subject-1")]
    [InlineData("contextId", "subject-1")]
    [InlineData("causedById", "subject-1")]
    [InlineData("identityName", "Display Name")]
    [InlineData("contextName", "Display Name")]
    [InlineData("causedByName", "Display Name")]
    [InlineData("identityUserName", "user-1")]
    [InlineData("contextUserName", "user-1")]
    [InlineData("causedByUserName", "user-1")]
    public async Task should_record_the_authorized_caller_and_never_the_request(string property, string expected)
    {
        var result = await Run("RecordCaller", Principal(("sub", "subject-1"), (ClaimTypes.Name, "Display Name"), ("preferred_username", "user-1")), "forged");

        Assert.Equal(expected, result.Events.Single().GetProperty(property).GetString());
    }

    [Fact]
    public void should_not_accept_the_identity_as_command_input() =>
        Assert.Equal(["Id"], _application.Value.GetTypes().Single(type => type.Name == "RecordConcepts").GetProperties().Select(property => property.Name));

    [Fact]
    public async Task should_wrap_concepts_in_every_production()
    {
        var result = await Run("RecordConcepts", Principal(("sub", Requester), (ClaimTypes.Name, "Display Name")));

        Assert.Equal(2, result.Events.Length);
        var name = Assert.Single(result.Events, payload => payload.TryGetProperty("name", out _));
        var requester = Assert.Single(result.Events, payload => payload.TryGetProperty("requester", out _));
        Assert.Equal("Display Name", name.GetProperty("name").GetProperty("value").GetString());
        Assert.Equal(Requester, requester.GetProperty("requester").GetProperty("value").GetString());
    }

    [Theory]
    [InlineData(true, Requester, 2)]
    [InlineData(true, "not-a-uuid", 0)]
    [InlineData(false, "not-a-uuid", 1)]
    public async Task should_read_the_caller_only_for_a_production_that_fires(bool track, string subject, int events)
    {
        var result = await Run("RecordConditionally", Principal(("sub", subject)), track);

        Assert.Equal(events, result.Events.Length);
        Assert.DoesNotContain(result.Messages, message => message.Contains(subject, StringComparison.Ordinal));
    }

    [Fact]
    public async Task should_record_empty_text_for_an_anonymous_caller()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "unverified"), new Claim(ClaimTypes.Name, "unverified")]));

        var result = await Run("RecordCaller", anonymous, "forged");

        Assert.All(result.Events.Single().EnumerateObject(), property => Assert.Equal(string.Empty, property.Value.GetString()));
    }

    [Fact]
    public async Task should_refuse_a_uuid_for_an_anonymous_caller()
    {
        var result = await Run("RecordConcepts", new ClaimsPrincipal(new ClaimsIdentity()));

        Assert.Empty(result.Events);
        Assert.Contains(result.Messages, message => message.Contains("$identity.id", StringComparison.Ordinal));
    }

    [Fact]
    public async Task should_fall_back_to_the_name_identifier()
    {
        var result = await Run("RecordCaller", Principal((ClaimTypes.NameIdentifier, "identifier-1")), "forged");

        Assert.Equal("identifier-1", result.Events.Single().GetProperty("identityId").GetString());
    }

    [Theory]
    [InlineData("sub", "$identity.id")]
    [InlineData(ClaimTypes.Name, "$identity.name")]
    [InlineData("preferred_username", "$identity.userName")]
    public async Task should_refuse_an_ambiguous_member_without_disclosing_it(string claim, string member)
    {
        var result = await Run("RecordCaller", Principal((claim, "first-value"), (claim, "second-value")), "forged");

        Assert.Empty(result.Events);
        Assert.Contains(result.Messages, message => message.Contains(member, StringComparison.Ordinal));
        Assert.DoesNotContain(result.Messages, message => message.Contains("-value", StringComparison.Ordinal));
    }

    [Fact]
    public async Task should_refuse_identities_that_disagree()
    {
        var result = await Run("RecordCaller", Principals(true), "forged");

        Assert.Empty(result.Events);
        Assert.Contains(result.Messages, message => message.Contains("$identity.id", StringComparison.Ordinal));
    }

    [Fact]
    public async Task should_not_read_an_unauthenticated_identity_next_to_an_authenticated_one()
    {
        var result = await Run("RecordCaller", Principals(false), "forged");

        Assert.Equal("identifier-1", result.Events.Single().GetProperty("identityId").GetString());
    }

    [Theory]
    [InlineData("sub", "$identity.id")]
    [InlineData(ClaimTypes.Name, "$identity.name")]
    [InlineData("preferred_username", "$identity.userName")]
    public async Task should_refuse_text_that_is_not_normalized(string claim, string member)
    {
        var result = await Run("RecordCaller", Principal((claim, "Jose\u0301")), "forged");

        Assert.Empty(result.Events);
        Assert.Contains(result.Messages, message => message.Contains(member, StringComparison.Ordinal));
    }

    // The runtime counterpart is Host's when_resolving_the_caller_of_a_command.
    static ClaimsPrincipal Principals(bool bothAuthenticated) => new(
    [
        new ClaimsIdentity([new Claim(bothAuthenticated ? "sub" : ClaimTypes.NameIdentifier, "identifier-1")], "spec"),
        new ClaimsIdentity([new Claim("sub", "identifier-2")], bothAuthenticated ? "spec" : null)
    ]);

    static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(claim => new Claim(claim.Type, claim.Value)), "spec", "preferred_username", ClaimTypes.Role));

    static Task<Outcome> Run(string command, ClaimsPrincipal principal, params object[] arguments)
    {
        var type = _application.Value.GetTypes().Single(type => type.Name == command);
        var execute = typeof(when_executing_caller_identity_mappings).GetMethod(nameof(Execute), BindingFlags.NonPublic | BindingFlags.Static)!;
        return (Task<Outcome>)execute.MakeGenericMethod(type).Invoke(null, [principal, (object[])["caller-event", .. arguments]])!;
    }

    static async Task<Outcome> Execute<TCommand>(ClaimsPrincipal principal, object[] arguments)
        where TCommand : class
    {
        var defaults = new ChronicleDefaults(new InMemoryClientArtifactsProvider
        {
            EventTypes = [.. _application.Value.GetTypes().Where(type => _eventTypes.Contains(type.Name, StringComparer.Ordinal))]
        });
        using var store = (EventStoreForTesting)defaults.EventStore;
        await using var scenario = new CommandScenario<TCommand>();
        using var appends = UseRenderedArtifacts(scenario, defaults);
        var accessor = new CurrentPrincipalAccessor(new HttpRequestContextAccessor());
        scenario.Services.AddSingleton<ICurrentPrincipalAccessor>(accessor);
        using var scope = accessor.BeginScope(principal);
        var result = await scenario.Execute((TCommand)Activator.CreateInstance(typeof(TCommand), arguments)!);
        Assert.False(result.HasExceptions, string.Join("; ", result.ExceptionMessages));
        var stored = await store.EventLog.GetFromSequenceNumber(EventSequenceNumber.First);
        return new(
            [.. stored.Select(appended => JsonSerializer.SerializeToElement(appended.Content, appended.Content.GetType(), _json))],
            [.. result.ValidationResults.Select(validation => validation.Message)]);
    }

    // The scenario discovered its artifacts before the rendered assembly was loaded, so they are registered explicitly.
    static IDisposable UseRenderedArtifacts<TCommand>(CommandScenario<TCommand> scenario, ChronicleDefaults defaults)
        where TCommand : class
    {
        var types = Substitute.For<ITypes>();
        types.All.Returns(_application.Value.GetTypes());
        scenario.Services.AddSingleton<IInstancesOf<ICommandHandlerProvider>>(new KnownInstancesOf<ICommandHandlerProvider>([new ModelBoundCommandHandlerProvider(types)]));
        var store = defaults.EventStore;
        scenario.Services.AddSingleton<IEventStore>(store);
        scenario.Services.AddSingleton<IUnitOfWorkManager>(store.UnitOfWorkManager);
        scenario.Services.AddSingleton<IEventTypes>(defaults.EventTypes);
        scenario.Services.AddSingleton<IEventSerializer>(defaults.EventSerializer);
        scenario.Services.AddSingleton<IEventLog>(store.EventLog);
        scenario.Services.AddSingleton<IEventSequence>(store.EventLog);
        var appended = (List<AppendedEventWithResult>)scenario.Context[ChronicleCommandScenarioExtender.AppendedEventsKey];
        return store.EventLog.AppendOperations.Subscribe(appended.AddRange);
    }

    sealed record Outcome(JsonElement[] Events, string[] Messages);
}
#endif
