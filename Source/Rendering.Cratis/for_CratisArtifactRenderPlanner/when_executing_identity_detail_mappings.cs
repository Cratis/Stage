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

public class when_executing_identity_detail_mappings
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
                  department = $identity.department
                  floor = $identity.floor
              event RequiredRecorded
                department String
              event OptionalRecorded
                department String optional
                floor Int optional
        """;

    static readonly string[] _eventTypes = ["RequiredRecorded", "OptionalRecorded"];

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
    [InlineData(null, true)]
    [InlineData("omitted", false)]
    [InlineData("input", false)]
    [InlineData("reaction", false)]
    public void should_admit_optional_payload_only_if_every_production_reads_the_claim(string? otherProducer, bool admitted)
    {
        var source = otherProducer switch
        {
            "reaction" => Source + "\n" + """
                    slice Automation ReplayCaller
                      reaction Replay
                        when RequiredRecorded
                          produces OptionalRecorded
                            for department
                            department = department
                            floor = 1
                """,
            "omitted" => WithOtherCommand(string.Empty),
            "input" => WithOtherCommand("\n          department = otherDepartment"),
            _ => Source
        };
        var plan = invoice_model.Plan(invoice_model.Compile(source));

        if (admitted)
        {
            Assert.True(plan.Success && plan.Degradations.IsEmpty, string.Join(Environment.NewLine, plan.Diagnostics));
        }
        else
        {
            Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Message.Contains("property 'department' is optional", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task should_append_each_concurrent_callers_claim()
    {
        var accessor = new CurrentPrincipalAccessor(new HttpRequestContextAccessor());
        using var ready = new Barrier(2);
        var results = await Task.WhenAll(
            Task.Run(() => Run("RecordRequired", true, [new("department", "North")], accessor, ready)),
            Task.Run(() => Run("RecordRequired", true, [new("Department", "South")], accessor, ready)));

        Assert.Equal(["North", "South"], results.Select(result => result.Payload!.Value.GetProperty("department").GetString()));
    }

    [Theory]
    [InlineData("RecordOptional", true, false, true)]
    [InlineData("RecordRequired", true, false, false)]
    [InlineData("RecordOptional", false, true, true)]
    [InlineData("RecordRequired", false, true, false)]
    public async Task should_treat_a_missing_or_unauthenticated_claim_as_absent(string command, bool authenticated, bool hasClaim, bool accepted)
    {
        var result = await Run(command, authenticated, hasClaim ? [new("department", "North")] : []);

        Assert.Equal(accepted, result.Payload is not null);
        if (result.Payload is { } payload)
        {
            Assert.False(payload.TryGetProperty("department", out _));
            Assert.False(payload.TryGetProperty("floor", out _));
        }
        else
        {
            Assert.NotEmpty(result.Messages);
        }
    }

    [Theory]
    [InlineData("not a number")]
    [InlineData("9223372036854775808")]
    public async Task should_refuse_an_incompatible_optional_claim_without_appending(string claim)
    {
        var result = await Run("RecordOptional", true, [new("floor", claim)]);

        Assert.Null(result.Payload);
        Assert.NotEmpty(result.Messages);
        Assert.DoesNotContain(result.Messages, message => message.Contains(claim, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("North", true)]
    [InlineData("South", false)]
    public async Task should_count_distinct_values_not_claim_instances(string secondClaim, bool accepted)
    {
        var result = await Run("RecordRequired", true, [new("department", "North"), new("Department", secondClaim)]);

        Assert.Equal(accepted, result.Payload is not null);
        if (result.Payload is { } payload) Assert.Equal("North", payload.GetProperty("department").GetString());
        else Assert.DoesNotContain(result.Messages, message => message.Contains("North", StringComparison.Ordinal) || message.Contains("South", StringComparison.Ordinal));
    }

    [Fact]
    public void should_not_emit_a_claim_resolver_when_no_command_reads_a_detail()
    {
        var source = Source.Replace("$identity.department", "\"Unassigned\"", StringComparison.Ordinal)
            .Replace("          floor = $identity.floor\n", string.Empty, StringComparison.Ordinal)
            .Replace("        department String optional\n        floor Int optional", "        department String", StringComparison.Ordinal);
        var plan = invoice_model.Plan(invoice_model.Compile(source));

        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        Assert.DoesNotContain(plan.Artifacts, artifact => artifact.RelativePath.EndsWith("CommandIdentityDetails.cs", StringComparison.Ordinal));
    }

    static string WithOtherCommand(string mapping)
    {
        const string anchor = "      event RequiredRecorded";
        const string command = """
                  command RecordOther
                    id String identifier
                    otherDepartment String
                    produces OptionalRecorded
                      for id
                      floor = $identity.floor
            """;
        return Source.Replace(anchor, $"{command}{mapping}\n{anchor}", StringComparison.Ordinal);
    }

    static Task<Outcome> Run(string command, bool authenticated, Claim[] claims, CurrentPrincipalAccessor? accessor = null, Barrier? ready = null)
    {
        var type = _application.Value.GetTypes().Single(type => type.Name == command);
        var execute = typeof(when_executing_identity_detail_mappings).GetMethod(nameof(Execute), BindingFlags.NonPublic | BindingFlags.Static)!;
        return (Task<Outcome>)execute.MakeGenericMethod(type).Invoke(null,
            [new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "spec" : null)), accessor ?? new CurrentPrincipalAccessor(new HttpRequestContextAccessor()), ready])!;
    }

    static async Task<Outcome> Execute<TCommand>(ClaimsPrincipal principal, CurrentPrincipalAccessor accessor, Barrier? ready)
        where TCommand : class
    {
        var defaults = new ChronicleDefaults(new InMemoryClientArtifactsProvider
        {
            EventTypes = [.. _application.Value.GetTypes().Where(type => _eventTypes.Contains(type.Name, StringComparer.Ordinal))]
        });
        using var store = (EventStoreForTesting)defaults.EventStore;
        await using var scenario = new CommandScenario<TCommand>();
        using var appends = UseRenderedArtifacts(scenario, defaults);
        scenario.Services.AddSingleton<ICurrentPrincipalAccessor>(accessor);
        using var scope = accessor.BeginScope(principal);
        if (ready is not null) Assert.True(ready.SignalAndWait(TimeSpan.FromSeconds(15)));
        var result = await scenario.Execute((TCommand)Activator.CreateInstance(typeof(TCommand), "caller-event")!);
        Assert.False(result.HasExceptions, string.Join("; ", result.ExceptionMessages));
        if (!result.IsSuccess)
        {
            Assert.Empty(scenario.AppendedEvents);
            return new(null, [.. result.ValidationResults.Select(validation => validation.Message)]);
        }

        var appended = Assert.Single(scenario.AppendedEvents);
        Assert.True(appended.Result.IsSuccess);
        var stored = Assert.Single(await store.EventLog.GetFromSequenceNumber(EventSequenceNumber.First));
        return new(JsonSerializer.SerializeToElement(stored.Content, stored.Content.GetType(), _json), []);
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

    sealed record Outcome(JsonElement? Payload, string[] Messages);
}
#endif
