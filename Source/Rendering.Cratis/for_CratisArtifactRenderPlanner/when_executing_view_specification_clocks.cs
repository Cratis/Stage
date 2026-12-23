// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using System.Xml.Linq;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_executing_view_specification_clocks(when_executing_view_specification_clocks.context fixture) : IClassFixture<when_executing_view_specification_clocks.context>
{
    [Theory]
    [InlineData("when_shows_is_projected_into_item_1")]
    [InlineData("when_shows_is_projected_into_item_2")]
    [InlineData("when_shows_plain_is_projected")]
    [InlineData("when_shows_by_id_is_queried")]
    [InlineData("when_score_accumulates_is_projected")]
    public void should_pass_the_rendered_expectations(string name) =>
        Assert.All(ResultsFor(name), result => Assert.Equal("Passed", result.Outcome));

    [Fact]
    void should_fail_an_incorrect_occurrence_expectation() =>
        Assert.Contains(ResultsFor("when_shows_wrong_time"), result => result.Outcome == "Failed");

    [Fact] void should_not_report_an_unsupported_clock() => Assert.DoesNotContain(fixture.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-024");

    GeneratedTestResult[] ResultsFor(string name)
    {
        var results = when_executing_reducer_fact_specifications.ResultsForSpecification(fixture.Results, name);
        Assert.NotEmpty(results);
        return results;
    }

    public class context : a_generated_application
    {
        public IReadOnlyList<ArtifactRenderDiagnostic> Diagnostics { get; private set; } = [];

        internal ImmutableArray<GeneratedTestResult> Results { get; private set; } = [];

        protected override bool DeferPlan => true;

        async Task Because()
        {
            try
            {
                var plan = await a_reducer_fact_specification.Plan(Source);
                Diagnostics = plan.Diagnostics;
                RenderApplication(plan);
                var trx = Path.Combine(_evidence.FullName, "view-clocks.trx");
                await Run("view-clocks.log", true, "test", "Projects.csproj", "-c", "Debug", "-warnaserror", "--nologo", "--logger", $"trx;LogFileName={trx}", "--filter", "FullyQualifiedName~when_shows|FullyQualifiedName~when_score_accumulates");
                Results = GeneratedTestResults.Read(XDocument.Load(trx));
            }
            finally
            {
                Cleanup();
            }
        }

        static string Source => a_reducer_fact_specification.Source.Replace(
            "specification ScoreAccumulates\n",
            "specification ScoreAccumulates\n        given clock \"2026-07-01T00:00:00Z\"\n",
            StringComparison.Ordinal) + "\n" + View;

        const string View = """
                slice StateChange AddItems
                  command Add
                    itemId TalkId identifier
                    produces Added
                      for itemId
                  event Added
                slice StateView Items
                  readmodel Item
                    itemId TalkId key
                    addedAt DateTime
                  projection ItemProjection => Item
                    from Added
                      itemId = $eventSourceId
                      addedAt = $eventContext.occurred
                  query ItemById => Item optional
                    by itemId TalkId
                  readmodel PlainItem
                    itemId TalkId key
                  projection PlainProjection => PlainItem
                    from Added
                      itemId = $eventSourceId
                  query PlainById => PlainItem optional
                    by itemId TalkId
                  specification Shows
                    given clock "2026-07-01T00:00:00Z"
                    given Added
                      for "11111111-1111-4111-8111-111111111111"
                    given Added
                      for "22222222-2222-4222-8222-222222222222"
                    then readmodel Item
                      itemId = "11111111-1111-4111-8111-111111111111"
                      addedAt = "2026-07-01T00:00:00Z"
                    then readmodel Item
                      itemId = "22222222-2222-4222-8222-222222222222"
                      addedAt = "2026-07-01T00:00:00Z"
                  specification ShowsPlain
                    given clock "2026-07-01T00:00:00Z"
                    given Added
                      for "11111111-1111-4111-8111-111111111111"
                    then readmodel PlainItem
                      itemId = "11111111-1111-4111-8111-111111111111"
                  specification ShowsById
                    given clock "2026-07-01T00:00:00Z"
                    given Added
                      for "11111111-1111-4111-8111-111111111111"
                    then query ItemById
                      arguments
                        itemId = "11111111-1111-4111-8111-111111111111"
                      result
                        itemId = "11111111-1111-4111-8111-111111111111"
                        addedAt = "2026-07-01T00:00:00Z"
                  specification ShowsWrongTime
                    given clock "2026-07-01T00:00:00Z"
                    given Added
                      for "11111111-1111-4111-8111-111111111111"
                    then readmodel Item
                      itemId = "11111111-1111-4111-8111-111111111111"
                      addedAt = "2026-07-02T00:00:00Z"
            """;
    }
}
#endif
