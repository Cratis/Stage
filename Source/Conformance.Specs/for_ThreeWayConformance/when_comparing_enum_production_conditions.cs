// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;
using Xunit.Abstractions;

namespace Cratis.Stage.Conformance.Specs.for_ThreeWayConformance;

public class when_comparing_enum_production_conditions(when_comparing_enum_production_conditions.context fixture, ITestOutputHelper output) : IClassFixture<when_comparing_enum_production_conditions.context>
{
    [Fact] void should_append_only_the_taken_events_on_every_path() => fixture.Outcomes.Count(outcome => outcome.EndsWith("Reference=Passed, Stage=Passed, Rendered=Passed", StringComparison.Ordinal)).ShouldEqual(3);
    [Fact] void should_match_all_three_executions() => ThreeWayOutcomes.Report(fixture, output);

    public class context : a_three_way_application
    {
        protected override string ApplicationName => "EnumConditions";
        protected override string ProjectFile => "EnumConditions.csproj";
        protected override bool RequireStageExecution => true;
        protected override IEnumerable<(string Form, ExecutableSemanticModel Model)> Models => [("enums", invoice_model.Compile(Source))];
        Task Because() => Verify();

        // The text property 'priority' shares its generated name with the enum that 'urgency' uses.
        const string Source = """
            concept DealId : Uuid
            concept Stage : Enum
              open = 0
              won = 1
              lost = 2
            concept Priority : Enum
              low
              high

            module Sales
              feature Deals
                slice StateChange MoveDeal
                  command MoveDeal
                    id DealId identifier
                    stage Stage
                    previous Stage
                    priority String
                    urgency Priority
                    produces DealMoved
                      for id
                      stage = stage
                    produces when stage == won
                      DealWon
                        for id
                    produces when stage == won or stage == lost
                      DealClosed
                        for id
                    produces when stage != previous and urgency == high
                      DealEscalated
                        for id
                        priority = priority
                  event DealMoved
                    stage Stage
                  event DealWon
                  event DealClosed
                  event DealEscalated
                    priority String
                  specification MovingToWon
                    when MoveDeal
                      id = "11111111-1111-4111-8111-111111111111"
                      stage = "won"
                      previous = "open"
                      priority = "soon"
                      urgency = "high"
                    then DealMoved
                      stage = "won"
                    then DealWon
                    then DealClosed
                    then DealEscalated
                      priority = "soon"
                  specification MovingToLost
                    when MoveDeal
                      id = "11111111-1111-4111-8111-111111111111"
                      stage = "lost"
                      previous = "open"
                      priority = "later"
                      urgency = "low"
                    then DealMoved
                      stage = "lost"
                    then DealClosed
                  specification StayingOpen
                    when MoveDeal
                      id = "11111111-1111-4111-8111-111111111111"
                      stage = "open"
                      previous = "open"
                      priority = "soon"
                      urgency = "high"
                    then DealMoved
                      stage = "open"
            """;
    }
}
#endif
