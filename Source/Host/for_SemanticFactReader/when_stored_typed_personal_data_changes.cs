// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Host.for_SemanticFactAppender.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticFactReader;

// Skipped unless STAGE_CHRONICLE_MONGO_CONNECTION names a Chronicle kernel.
public class when_stored_typed_personal_data_changes
{
    const string Source = """
        concept Birthday : Date pii
        concept Seen : DateTime pii
        concept Reference : Uuid pii
        concept PersonalName : String pii
        type Contact
          name PersonalName
          birthday Birthday
        module Records
          feature Registration
            slice StateChange Register
              command Register
                id String identifier
                birthday Birthday
                seen Seen
                reference Reference
                anniversary Birthday optional
                contact Contact
                names PersonalName[]
                produces Registered
                  for id
                  birthday = birthday
                  seen = seen
                  reference = reference
                  anniversary = anniversary
                  contact = contact
                  names = names
              event Registered
                birthday Birthday
                seen Seen
                reference Reference
                anniversary Birthday optional
                contact Contact
                names PersonalName[]
            slice StateView Summary
              readmodel Summary
                recordId String key
                birthday Birthday
                seen Seen
                reference Reference
                anniversary Birthday optional
                contact Contact
                names PersonalName[]
              projection SummaryProjection => Summary
                from Registered key $eventSourceId
                  recordId = $eventSourceId
                  birthday = birthday
                  seen = seen
                  reference = reference
                  anniversary = anniversary
                  contact = contact
                  names = names
              query All => Summary[]
        """;

    // An erased encryption key is erased in every event store of the kernel, so each run needs its own records.
    static readonly string _record1 = $"record-1-{Guid.NewGuid():N}";
    static readonly string _record2 = $"record-2-{Guid.NewGuid():N}";
    static readonly string[] _recorded = ["1980-02-03", "2020-01-02", "0b0e7a52", "1999-09-09", "Synthetic", "1970-07-07", "Nickname"];

    [PinnedKernelFact]
    public async Task should_keep_answering_in_every_running_host_and_after_a_restart()
    {
        var name = $"StagePersonal{Guid.NewGuid():N}";
        var plan = compiled_plan.From(Source);
        using var client = new ChronicleClient(new ChronicleOptions(PinnedKernelFactAttribute.Connection));
        var clock = new a_comparison_clock();
        using var first = Runtime(client, name, plan, clock, await SemanticChronicleRegistration.Register(client, name, plan));
        await Record(first, _record1);
        await Record(first, _record2);
        using var second = Runtime(client, name, plan, clock, await SemanticChronicleRegistration.Register(client, name, plan));
        var before = await Rows(first);
        Assert.All(_recorded, value => Assert.Contains(value, before[_record1], StringComparison.Ordinal));
        Assert.Equal(before, await Rows(second));

        var store = await client.GetEventStore(name);
        await store.PII.DeleteEncryptionKeyFor(_record1);
        clock.Advance(TimeSpan.FromSeconds(30));
        var after = await Rows(first);

        Assert.All(_recorded, value => Assert.DoesNotContain(value, after[_record1], StringComparison.Ordinal));
        Assert.Equal(before[_record2], after[_record2]);
        Assert.Equal(after, await Rows(second));
        using var restarted = Runtime(client, name, plan, clock, await SemanticChronicleRegistration.Register(client, name, plan));
        Assert.Equal(after, await Rows(restarted));
    }

    static SemanticRuntime Runtime(ChronicleClient client, string name, SemanticExecutionPlan plan, TimeProvider clock, SemanticWorld world)
    {
        var reader = new SemanticFactReader(client, new StageEventStoreName(name), plan);
        return new(plan, new SemanticFactAppender(client, new StageEventStoreName(name), plan), world) { FactReader = reader, PersonalFacts = reader, ComparisonTime = clock };
    }

    static async Task Record(SemanticRuntime runtime, string id)
    {
        var result = await runtime.Execute(
            runtime.Plan.Commands.Values.Single(),
            new Dictionary<string, JsonElement>
            {
                ["id"] = JsonSerializer.SerializeToElement(id),
                ["birthday"] = JsonSerializer.SerializeToElement("1980-02-03"),
                ["seen"] = JsonSerializer.SerializeToElement("2020-01-02T03:04:05.0000000+00:00"),
                ["reference"] = JsonSerializer.SerializeToElement("0b0e7a52-5717-4562-b3fc-2c963f66afa6"),
                ["anniversary"] = JsonSerializer.SerializeToElement("1999-09-09"),
                ["contact"] = JsonSerializer.SerializeToElement(new { name = "Synthetic", birthday = "1970-07-07" }),
                ["names"] = JsonSerializer.SerializeToElement(new[] { "Nickname" })
            },
            new ClaimsPrincipal(),
            new(DateTimeOffset.UtcNow, "caller", "Caller", "user"),
            false);
        Assert.True(result is SemanticAccepted, $"{result} {runtime.FaultReason}");
    }

    static async Task<Dictionary<string, string>> Rows(SemanticRuntime runtime)
    {
        var model = runtime.Plan.ReadModels.Values.Single();
        var instances = await runtime.ReadModels(model.Id);
        return instances
            .Select(instance => model.Properties.ToDictionary(
                property => property.Name,
                property => instance.Values.FirstOrDefault(value => value.TargetProperty == property.Id) is { } held ? SemanticJsonValues.ToObject(held.Value, property.Type, runtime.Plan.Model.Application) : null))
            .ToDictionary(row => row["recordId"]!.ToString()!, row => JsonSerializer.Serialize(row));
    }
}
