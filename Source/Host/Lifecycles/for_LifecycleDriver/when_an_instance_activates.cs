// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Lifecycles.for_LifecycleAdmission.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Lifecycles;
using Cratis.Stage.Semantics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cratis.Stage.Host.Lifecycles.for_LifecycleDriver;

public class when_an_instance_activates
{
    [Fact]
    async Task should_run_the_entry_effects_of_the_starting_state_once()
    {
        var sent = await Perform(source => source.Replace("state Draft initial", "state Draft initial\n    entering invokes TagInvoice", StringComparison.Ordinal), "RegisterInvoice", "MarkInvoiceOverdue");
        Assert.Equal(["TagInvoice"], sent);
    }

    [Fact]
    async Task should_run_the_entry_effects_of_the_state_the_read_model_names()
    {
        var sent = await Perform(source => source.Replace("status  = \"draft\"", "status  = \"sent\"", StringComparison.Ordinal), "RegisterInvoice", "SendInvoice");
        Assert.Equal(["ChargeFee"], sent);
    }

    [Fact]
    async Task should_run_the_entry_effects_of_the_starting_state_before_those_of_a_transition()
    {
        // The first event projects the draft status, so the instance starts in Draft and then takes the transition on the same event.
        var sent = await Perform(
            source => source
                .Replace("state Draft initial", "state Draft initial\n    entering invokes TagInvoice", StringComparison.Ordinal)
                .Replace("on InvoiceSent -> Sent", "on InvoiceRegistered -> Sent\n    on InvoiceSent -> Sent", StringComparison.Ordinal),
            "RegisterInvoice");
        Assert.Equal(["TagInvoice", "ChargeFee"], sent);
    }

    [Fact]
    async Task should_start_a_workflow_without_compute_from_a_state_entry_even_if_it_declares_an_event_trigger()
    {
        var plan = a_lifecycle_source.Plan(a_lifecycle_source.RenderableSource.Replace("entering start Collect", "entering start Collect\n    entering start Nudge", StringComparison.Ordinal));
        var runtime = new a_semantic_fact_log().Runtime(plan, SemanticWorld.Empty);
        var effects = new RecordedEffects();
        using var driver = new LifecycleDriver(plan, runtime, runtime, effects, ImmutableHashSet.Create("Nudge"), NullLogger.Instance);
        await Execute(runtime, plan, "RegisterInvoice");
        await Execute(runtime, plan, "SendInvoice");
        await driver.Pump();
        Assert.Equal(["Nudge"], effects.Started);
    }

    static async Task<IReadOnlyList<string>> Perform(Func<string, string> change, params string[] commands)
    {
        var plan = a_lifecycle_source.Plan(change(a_lifecycle_source.Source));
        var runtime = new a_semantic_fact_log().Runtime(plan, SemanticWorld.Empty);
        var effects = new RecordedEffects();
        using var driver = new LifecycleDriver(plan, runtime, runtime, effects, ImmutableHashSet<string>.Empty, NullLogger.Instance);
        foreach (var name in commands)
        {
            await Execute(runtime, plan, name);
            await driver.Pump();
        }

        return effects.Sent;
    }

    static async Task Execute(ISemanticRuntime runtime, SemanticExecutionPlan plan, string name)
    {
        var payload = new Dictionary<string, JsonElement> { ["invoiceId"] = JsonSerializer.SerializeToElement(a_lifecycle_source.InvoiceId) };
        if (name == "RegisterInvoice") payload["lines"] = JsonSerializer.SerializeToElement(new[] { new { sku = "A" } });
        var command = plan.Commands.Values.Single(candidate => candidate.Name == name);
        Assert.IsType<SemanticAccepted>(await runtime.Execute(command, payload, new ClaimsPrincipal(), new(DateTimeOffset.UtcNow, "spec", "spec", "spec"), false));
    }

    sealed class RecordedEffects : ILifecycleEffects
    {
        public List<string> Sent { get; } = [];

        public List<string> Started { get; } = [];

        public Task Send(SemanticCommand command, SemanticValue key, ImmutableArray<SemanticPropertyValue> subject)
        {
            Sent.Add(command.Name);
            return Task.CompletedTask;
        }

        public Task Invoke(StateEntryInvocation invocation, ImmutableArray<SemanticPropertyValue> subject) => Task.CompletedTask;

        public Task Start(SemanticWorkflow workflow, SemanticValue key, string deduplication, ImmutableArray<SemanticPropertyValue> subject)
        {
            Started.Add(workflow.Name);
            return Task.CompletedTask;
        }

        public Task Resume(SemanticWorkflow workflow, string node, SemanticValue key) => Task.CompletedTask;
    }
}
