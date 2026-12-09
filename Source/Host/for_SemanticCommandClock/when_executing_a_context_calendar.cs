// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticCommandClock;

public class when_executing_a_context_calendar
{
    [Theory]
    [InlineData("billingZone", "Pacific/Auckland", "11:30", 1)]
    [InlineData("billingZone", "Pacific/Auckland", "10:30", 0)]
    [InlineData("timeZone", "Pacific/Auckland", "11:30", 1)]
    [InlineData("billingZone", null, "11:30", null)]
    [InlineData("billingZone", "", "11:30", null)]
    [InlineData("billingZone", "Not/A_Zone", "11:30", null)]
    public async Task should_use_only_the_zone_supplied_by_the_host(string member, string? zone, string time, int? factCount)
    {
        var result = await Execute(member, zone, time, invoke: false);
        if (factCount is { } count) Assert.IsType<SemanticAccepted>(result).Facts.Length.ShouldEqual(count);
        else Assert.IsType<SemanticRejected>(result).Category.ShouldEqual(SemanticRejectionCategory.Contract);
    }

    [Fact]
    public async Task should_supply_the_zone_to_a_reaction_invocation()
    {
        var result = await Execute("billingZone", "Pacific/Auckland", "11:30", invoke: true);
        Assert.IsType<SemanticAccepted>(result).Facts.Length.ShouldEqual(2);
    }

    static async Task<SemanticExecutionResult> Execute(string member, string? zone, string time, bool invoke)
    {
        var declaration = member == "timeZone" ? string.Empty : "context\n  billingZone time zone\n";
        var source = declaration + $$"""
            module Scheduling
              feature Windows
                slice StateChange Keep
                  command Keep
                    id String identifier
                    at DateTime
                    calendar from $context.{{member}}
                    produces when date of at == today
                      Kept
                        for id
                  event Kept
                slice StateChange Request
                  command Request
                    id String identifier
                    at DateTime
                    produces Requested
                      for id
                      id = id
                      at = at
                  event Requested
                    id String
                    at DateTime
                slice Automation FollowUp
                  reaction KeepRequested
                    runs as system
                    when Requested
                      id
                      at
                      invokes Keep
                        id = id
                        at = at
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("LiveContextCalendar"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("LiveContextCalendar", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var compiled = SemanticExecutionPlan.Compile(compilation.Value.Model);
        Assert.True(compiled.Success, string.Join(';', compiled.Issues));
        var plan = compiled.Plan!;
        var command = plan.Commands.Values.Single(command => command.Name == (invoke ? "Request" : "Keep"));
        var values = new Dictionary<string, string?>();
        if (zone is not null) values[$"Stage:Calendar:Context:{member}"] = zone;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var zones = SemanticCalendarOptions.FromConfiguration(configuration);

        var appender = Substitute.For<IAppendSemanticFacts, IAppendSemanticFactsAtTail, ISemanticFactTail>();
        ((ISemanticFactTail)appender).Tail().Returns(ulong.MaxValue);
        var runtime = SemanticRuntimeHosting.Create(plan, appender, zones);
        using var lifetime = (IDisposable)runtime;
        var properties = new Dictionary<string, JsonElement>
        {
            ["id"] = JsonSerializer.SerializeToElement("window"),
            ["at"] = JsonSerializer.SerializeToElement($"2026-03-10T{time}:00.0000000Z")
        };
        var occurrence = new SemanticCommandOccurrence(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero), "subject", "Name", "user");
        return await runtime.Execute(command, properties, new ClaimsPrincipal(), occurrence, validateOnly: !invoke);
    }
}
