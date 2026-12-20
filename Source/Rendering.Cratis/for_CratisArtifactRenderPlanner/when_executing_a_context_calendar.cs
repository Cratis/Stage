// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_executing_a_context_calendar : a_generated_application
{
    const string Source = """
        context
          billingZone time zone
        module Billing
          feature Invoicing
            slice StateChange Invoice
              command Issue
                id String identifier
                expectedDay Date
                calendar from $context.billingZone
                validate
                  expectedDay == today
                produces when expectedDay == today
                  Issued
                    for id
                    day = today
              event Issued
                day Date
              specification ConfiguredCalendar
                given time zone "Pacific/Auckland"
                given clock "2026-03-10T12:00:00Z"
                when Issue
                  id = "modeled-invoice"
                  expectedDay = "2026-03-11"
                then Issued
                  for "modeled-invoice"
                  day = "2026-03-11"
        """;

    const string Proof = """
        // Copyright (c) Cratis. All rights reserved.
        // Licensed under the MIT license. See LICENSE file in the project root for full license information.

        using Cratis.Arc.Chronicle.Testing.Commands;
        using Cratis.Arc.Testing.Commands;
        using Cratis.Chronicle.EventSequences;
        using Invoices.Billing.Invoicing.Invoice;
        using Invoices.GeneratedCommands;
        using Microsoft.Extensions.Configuration;
        using Microsoft.Extensions.DependencyInjection;
        using Xunit;

        namespace Invoices.CalendarProof;

        public class when_dispatching_with_a_context_calendar
        {
            [Theory]
            [InlineData("Pacific/Auckland", true)]
            [InlineData(null, false)]
            [InlineData("Not/A_Zone", false)]
            public async Task should_use_the_configured_day_or_reject_without_appending(string? zone, bool accepted)
            {
                using var scenario = new CommandScenario<Issue>();
                scenario.Clock(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero));
                var settings = new Dictionary<string, string?>();
                if (zone is not null) settings["Calendar:Context:billingZone"] = zone;
                scenario.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
                CommandCalendar.Register(scenario.Services);
                var day = new DateOnly(2026, 3, 11);

                var result = await scenario.Execute(new Issue("invoice", day));

                Assert.True(result.IsSuccess == accepted, $"Authorized={result.IsAuthorized}; validation={System.Text.Json.JsonSerializer.Serialize(result.ValidationResults)}; exceptions={string.Join("; ", result.ExceptionMessages)}");
                if (!accepted)
                {
                    Assert.False(result.IsValid);
                    Assert.NotEmpty(result.ValidationResults);
                    Assert.Empty(result.ExceptionMessages);
                    Assert.Empty(scenario.AppendedEvents);
                    return;
                }
                var stored = Assert.Single(await scenario.EventLog.GetFromSequenceNumber(EventSequenceNumber.First));
                Assert.Equal(day, Assert.IsType<Issued>(stored.Content).Day);
            }
        }
        """;

    protected override ArtifactRenderPlan CreatePlan() => invoice_model.Plan(invoice_model.Compile(Source));

    [Fact]
    public async Task should_dispatch_with_the_configured_calendar()
    {
        AddGeneratedSpecification("when_dispatching_with_a_context_calendar.cs", Proof);
        await Run("context-calendar-build.log", "build", "InvoiceApp.csproj", "-c", "Debug", "-warnaserror", "--nologo");
        await Run("context-calendar-proof.log", "test", "InvoiceApp.csproj", "-c", "Debug", "--no-build", "--no-restore", "--nologo", "--filter", "FullyQualifiedName~when_dispatching_with_a_context_calendar|FullyQualifiedName~when_configured_calendar");
    }
}
#endif
