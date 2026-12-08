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

public class when_executing_a_configurable_calendar
{
    [Theory]
    [InlineData("2026-03-29T00:30:00.0000000+01:00", true)]
    [InlineData("2026-03-28T23:00:00.0000000+01:00", false)]
    public async Task should_use_the_declared_default_for_live_commands(string at, bool accepted)
    {
        const string source = """
            time zone configurable default "Europe/Berlin"
            module Scheduling
              feature Windows
                slice StateChange Keep
                  command Keep
                    id String identifier
                    at DateTime
                    validate
                      require date of at == today
                    produces Kept
                      for id
                  event Kept
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("LiveConfigurableCalendar"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("LiveConfigurableCalendar", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var compiled = SemanticExecutionPlan.Compile(compilation.Value.Model);
        Assert.True(compiled.Success, string.Join(';', compiled.Issues));
        var plan = compiled.Plan!;
        var command = plan.Commands.Values.Single();
        new SemanticRuntimeAdmission(plan).Entries.Single(entry => entry.Artifact == command.Id.ToString()).Status.ShouldEqual("supported");

        var runtime = SemanticRuntimeHosting.Create(plan, Substitute.For<IAppendSemanticFacts>());
        using var lifetime = (IDisposable)runtime;
        var properties = new Dictionary<string, JsonElement>
        {
            ["id"] = JsonSerializer.SerializeToElement("window"),
            ["at"] = JsonSerializer.SerializeToElement(at)
        };
        var occurrence = new SemanticCommandOccurrence(new DateTimeOffset(2026, 3, 28, 23, 30, 0, TimeSpan.Zero), "subject", "Name", "user");
        var result = await runtime.Execute(command, properties, new ClaimsPrincipal(), occurrence, true);
        if (accepted) Assert.Single(Assert.IsType<SemanticAccepted>(result).Facts);
        else Assert.IsType<SemanticRejected>(result).Category.ShouldEqual(SemanticRejectionCategory.Validation);
    }
}
