// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_a_clock_offset_exceeds_the_supported_range : Specification
{
    [Theory]
    [InlineData("today + 2147483647 days", "2026-03-29T12:00:00Z", false, true)]
    [InlineData("date of now - 87649416 hours", "2026-03-29T12:00:00Z", true, true)]
    [InlineData("today + 1 day", "9999-12-31T12:00:00Z", false, false)]
    [InlineData("date of now + 1 minute", "9999-12-31T23:59:30Z", true, false)]
    public async Task should_refuse_an_impossible_offset_or_report_an_out_of_range_occurrence(string clock, string instant, bool production, bool impossible)
    {
        var plan = Compile(clock, instant, production);
        var specification = plan.Specifications.Values.Single();
        var refusal = SemanticSpecificationAdmission.Check(plan, specification);
        if (impossible)
        {
            Assert.NotNull(refusal);
            refusal.Capability.ShouldEqual(StageExecutionCapability.PlanIssue);
            return;
        }

        refusal.ShouldBeNull();
        var report = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new());
        report.Results.Single().Outcome.ShouldEqual(SemanticSpecificationOutcome.Unsupported);
        Assert.IsType<SemanticRejected>(await Execute(plan, instant)).Category.ShouldEqual(SemanticRejectionCategory.Contract);
    }

    static async Task<SemanticExecutionResult> Execute(SemanticExecutionPlan plan, string instant)
    {
        var runtime = SemanticRuntimeHosting.Create(plan, Substitute.For<IAppendSemanticFacts>());
        using var lifetime = (IDisposable)runtime;
        var values = new Dictionary<string, JsonElement>
        {
            ["id"] = JsonSerializer.SerializeToElement("window"),
            ["at"] = JsonSerializer.SerializeToElement("2026-03-29")
        };
        var occurrence = new SemanticCommandOccurrence(DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture), "caller", "Caller", "caller");
        return await runtime.Execute(plan.Commands.Values.Single(), values, new ClaimsPrincipal(), occurrence, true);
    }

    static SemanticExecutionPlan Compile(string clock, string instant, bool production)
    {
        var source = """
            time zone "Europe/Berlin"
            module Scheduling
              feature Windows
                slice StateChange Keep
                  command Keep
                    id String identifier
                    at Date
            """ + "\n" + (production
                ? $"        produces when at <= {clock}\n          Kept\n            for id\n            at = at\n"
                : $"        validate\n          at <= {clock}\n        produces Kept\n          for id\n          at = at\n") + $$"""
                  event Kept
                    at Date
                  specification Window
                    given clock "{{instant}}"
                    when Keep
                      id = "window"
                      at = "2026-03-29"
                    then Kept
                      at = "2026-03-29"
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("ClockOffsetOverflow"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("ClockOffsetOverflow", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model);
        Assert.True(plan.Success, string.Join(';', plan.Issues));
        return plan.Plan!;
    }
}
