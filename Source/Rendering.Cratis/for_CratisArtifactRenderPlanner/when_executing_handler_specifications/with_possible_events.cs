// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_executing_handler_specifications.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_executing_handler_specifications;

public class with_possible_events : a_handler_application
{
    const string Handler = """
        if (context.Command.LineIds.IsEmpty) return;
        result.Add(new OrderStarted());
        var line = context.Command.LineIds[0];
        if (line == global::System.Guid.Empty) result.Add(context.Command.OrderId, new LinePlaced());
        foreach (var id in context.Command.LineIds) result.Add(id, new LinePlaced());
        result.Add(new OrderPlaced());
        """;

    const string Probe = """
        #if DEBUG
        using Cratis.Arc.Chronicle.Testing.Commands;
        using Cratis.Arc.Testing.Commands;
        using Cratis.Chronicle.EventSequences;
        using Microsoft.Extensions.Configuration;
        using Microsoft.Extensions.DependencyInjection;
        using Orders.Orders.Ordering.Place;
        using Xunit;

        namespace Orders.HandlerResultProbe;

        public class when_executing_a_possible_events_handler
        {
            static readonly Guid Order = Guid.Parse("003d5dec-3553-469e-8f80-9f5c42a861de");
            static readonly Guid Line = Guid.Parse("ad5f20b8-5100-4ed0-83db-ab4fc16bcfbf");

            [Theory]
            [InlineData(false)]
            [InlineData(true)]
            public async Task should_append_only_the_emitted_events_in_body_order(bool empty)
            {
                using var scenario = new CommandScenario<PlaceOrder>();
                var result = await scenario.Execute(new PlaceOrder(Order, empty ? [] : [Line]));
                Assert.True(result.IsSuccess, string.Join("; ", result.ExceptionMessages));
                var stored = await scenario.EventLog.GetFromSequenceNumber(EventSequenceNumber.First);
                (Type, string)[] expected = empty ? [] : [(typeof(OrderStarted), Order.ToString()), (typeof(LinePlaced), Line.ToString()), (typeof(OrderPlaced), Order.ToString())];
                Assert.Equal(expected, stored.Select(item => (item.Content.GetType(), item.Context.EventSourceId.Value)));
            }

            [Theory]
            [InlineData(1, true, false, "not in the command collection")]
            [InlineData(1000, false, false, "maximum of 1000 events")]
            [InlineData(1, false, true, "requires effective read protection On")]
            public async Task should_fail_without_appending_even_a_valid_prefix(int count, bool outsideCollection, bool protectionOff, string reason)
            {
                using var scenario = new CommandScenario<PlaceOrder>();
                if (protectionOff)
                {
                    var settings = new Dictionary<string, string?> { ["Cratis:Arc:ReadProtection:MaximumMode"] = "Off" };
                    scenario.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
                }

                var result = await scenario.Execute(new PlaceOrder(Order, Enumerable.Repeat(outsideCollection ? Guid.Empty : Line, count).ToArray()));
                Assert.False(result.IsSuccess);
                Assert.True(result.HasExceptions);
                Assert.Contains(result.ExceptionMessages, message => message.Contains(reason, StringComparison.Ordinal));
                Assert.Empty(scenario.AppendedEvents);
                Assert.Empty(await scenario.EventLog.GetFromSequenceNumber(EventSequenceNumber.First));
            }
        }
        #endif
        """;

    protected override ArtifactRenderPlan CreatePlan() => handler_model.Plan(handler_model.PossibleRequest(Handler));

    async Task Because()
    {
        AddGeneratedSpecification("HandlerResultProbe.cs", Probe);
        await ExecuteSpecifications();
    }

    [Fact] void should_pass_all_generated_command_scenarios() => Results.Count(result => string.Equals(result.Outcome, "Passed", StringComparison.Ordinal)).ShouldEqual(5);
}
#endif
