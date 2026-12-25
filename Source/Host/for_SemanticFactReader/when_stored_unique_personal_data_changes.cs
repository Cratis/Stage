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
public class when_stored_unique_personal_data_changes
{
    const string Source = """
        concept PersonalName : String pii
        module Records
          feature Registration
            slice StateChange Register
              command Register
                id String identifier
                name PersonalName
                produces Registered
                  for id
                  name = name
              constraint UniqueName
                unique name on Registered
              event Registered
                name PersonalName
        """;

    // An erased encryption key is erased in every event store of the kernel, so each run needs its own records.
    static readonly string _run = Guid.NewGuid().ToString("N");

    [PinnedKernelFact]
    public async Task should_restart_and_keep_the_remaining_values_unique()
    {
        var name = $"StagePersonal{Guid.NewGuid():N}";
        var plan = compiled_plan.From(Source);
        using var client = new ChronicleClient(new ChronicleOptions(PinnedKernelFactAttribute.Connection));
        using var first = Runtime(client, name, plan, await SemanticChronicleRegistration.Register(client, name, plan));
        Assert.IsType<SemanticAccepted>(await Record(first, $"record-1-{_run}", "Synthetic One"));
        Assert.IsType<SemanticAccepted>(await Record(first, $"record-2-{_run}", "Synthetic Two"));
        Assert.IsType<SemanticAccepted>(await Record(first, $"record-3-{_run}", "Synthetic Three"));

        var store = await client.GetEventStore(name);
        await store.PII.DeleteEncryptionKeyFor($"record-1-{_run}");
        await store.PII.DeleteEncryptionKeyFor($"record-2-{_run}");
        using var restarted = Runtime(client, name, plan, await SemanticChronicleRegistration.Register(client, name, plan));

        Assert.Equal(3, (await restarted.Facts()).Length);
        Assert.IsType<SemanticRejected>(await Record(restarted, $"record-4-{_run}", "Synthetic Three"));
        Assert.IsType<SemanticAccepted>(await Record(restarted, $"record-5-{_run}", "Synthetic Five"));
        Assert.Null(restarted.FaultReason);
    }

    static SemanticRuntime Runtime(ChronicleClient client, string name, SemanticExecutionPlan plan, SemanticWorld world)
    {
        var reader = new SemanticFactReader(client, new StageEventStoreName(name), plan);
        return new(plan, new SemanticFactAppender(client, new StageEventStoreName(name), plan), world) { FactReader = reader, PersonalFacts = reader };
    }

    static Task<SemanticExecutionResult> Record(SemanticRuntime runtime, string id, string name) => runtime.Execute(
        runtime.Plan.Commands.Values.Single(),
        new Dictionary<string, JsonElement>
        {
            ["id"] = JsonSerializer.SerializeToElement(id),
            ["name"] = JsonSerializer.SerializeToElement(name)
        },
        new ClaimsPrincipal(),
        new(DateTimeOffset.UtcNow, "caller", "Caller", "user"),
        false);
}
