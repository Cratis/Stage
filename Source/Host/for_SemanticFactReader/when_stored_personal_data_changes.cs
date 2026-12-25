// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Host.for_SemanticFactAppender.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactReader;

// Skipped unless STAGE_CHRONICLE_MONGO_CONNECTION names a Chronicle kernel.
public class when_stored_personal_data_changes
{
    const string Seed = """
        seed
          for "seeded"
            Registered
              name = "Synthetic Seed"
              number = 11
              token = "synthetic-token"
        """;

    // An erased encryption key is erased in every event store of the kernel, so each run needs its own records.
    static readonly string _record1 = $"record-1-{Guid.NewGuid():N}";
    static readonly string _record2 = $"record-2-{Guid.NewGuid():N}";
    static readonly TimeSpan _interval = TimeSpan.FromSeconds(30);

    [PinnedKernelFact]
    public async Task should_answer_with_what_the_event_log_returns_in_every_running_host()
    {
        var name = $"StagePersonal{Guid.NewGuid():N}";
        var (plan, seeds) = Model();
        using var client = new ChronicleClient(new ChronicleOptions(PinnedKernelFactAttribute.Connection));
        var clock = new a_comparison_clock();
        using var first = Runtime(client, name, plan, clock, await SemanticChronicleRegistration.Register(client, name, plan, seeds));
        await Record(first, _record1, "Synthetic One");
        await Record(first, _record2, "Synthetic Two");
        using var second = Runtime(client, name, plan, clock, await SemanticChronicleRegistration.Register(client, name, plan, seeds));
        var before = await Rows(first);
        Assert.Contains($"{_record1}|Synthetic One|37", before);
        Assert.Equal(before, await Rows(second));

        var store = await client.GetEventStore(name);
        await store.PII.DeleteEncryptionKeyFor(_record1);
        clock.Advance(_interval);
        var after = await Rows(first);

        Assert.DoesNotContain(after, row => row.Contains("Synthetic One", StringComparison.Ordinal));
        Assert.Contains($"{_record1}||0", after);
        Assert.Equal(before.Where(row => !row.StartsWith($"{_record1}|", StringComparison.Ordinal)), after.Where(row => !row.StartsWith($"{_record1}|", StringComparison.Ordinal)));
        Assert.Equal(after, await Rows(second));
        Assert.Null(first.FaultReason);
        Assert.Null(second.FaultReason);
    }

    [PinnedKernelFact]
    public async Task should_read_the_same_facts_in_the_same_order_as_a_running_host_holds()
    {
        var name = $"StagePersonal{Guid.NewGuid():N}";
        var (plan, seeds) = Model();
        using var client = new ChronicleClient(new ChronicleOptions(PinnedKernelFactAttribute.Connection));
        using var runtime = Runtime(client, name, plan, new a_comparison_clock(), await SemanticChronicleRegistration.Register(client, name, plan, seeds));
        await Record(runtime, _record1, "Synthetic One");
        await Record(runtime, _record2, "Synthetic Two");
        var personal = new SemanticPersonalData(plan);
        var facts = await runtime.Facts();
        var held = facts.Where(personal.IsIn).ToArray();

        var stored = await new SemanticFactReader(client, new StageEventStoreName(name), plan).Read(personal.Events, (ulong)facts.Length - 1);

        Assert.Equal(3, held.Length);
        Assert.Equal(held.Length, stored.Length);
        Assert.All(held.Zip(stored), pair => Assert.True(SemanticPersonalData.AreSameEvent(pair.First, pair.Second) && personal.Same(pair.First, pair.Second)));
    }

    static (SemanticExecutionPlan Plan, SemanticSeedPlan Seeds) Model()
    {
        const string source = for_SemanticChronicleRegistration.given.a_compliance_store.Source;
        var plan = compiled_plan.From(source);
        var syntax = new ScreenplayCompiler().Compile($"{source}\n{Seed}");
        Assert.True(syntax.Success, string.Join(Environment.NewLine, syntax.Diagnostics.Select(diagnostic => $"{diagnostic.Code}: {diagnostic.Message}")));
        return (plan, SemanticSeeds.Admit(SemanticSeeds.Create(syntax.Value.Seeds, plan), plan));
    }

    static SemanticRuntime Runtime(ChronicleClient client, string name, SemanticExecutionPlan plan, TimeProvider clock, SemanticWorld world)
    {
        var reader = new SemanticFactReader(client, new StageEventStoreName(name), plan);
        return new(plan, new SemanticFactAppender(client, new StageEventStoreName(name), plan), world) { FactReader = reader, PersonalFacts = reader, ComparisonTime = clock };
    }

    static async Task Record(SemanticRuntime runtime, string id, string name) => Assert.IsType<SemanticAccepted>(await runtime.Execute(
        runtime.Plan.Commands.Values.Single(),
        new Dictionary<string, JsonElement>
        {
            ["id"] = JsonSerializer.SerializeToElement(id),
            ["name"] = JsonSerializer.SerializeToElement(name),
            ["number"] = JsonSerializer.SerializeToElement(37),
            ["token"] = JsonSerializer.SerializeToElement("synthetic-token")
        },
        new ClaimsPrincipal(),
        new(DateTimeOffset.UtcNow, "caller", "Caller", "user"),
        false));

    static async Task<string[]> Rows(SemanticRuntime runtime)
    {
        var model = runtime.Plan.ReadModels.Values.Single();
        string[] shown = ["recordId", "name", "number"];
        var properties = shown.Select(name => model.Properties.Single(property => property.Name == name).Id).ToArray();
        var instances = await runtime.ReadModels(model.Id);
        return [.. instances.Select(instance => string.Join('|', properties.Select(property => SemanticJsonValues.ToObject(instance.Values.Single(value => value.TargetProperty == property).Value))))];
    }
}
