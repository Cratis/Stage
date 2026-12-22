// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Execution.for_BodyWorkerSupervisor;

public class when_a_compute_reply_has_the_wrong_shape : Specification
{
    [Theory]
    [InlineData("outlet")]
    [InlineData("field")]
    [InlineData("value")]
    [InlineData("outcome")]
    async Task should_fault_and_discard_the_worker(string mismatch)
    {
        var root = Path.GetFullPath("../../../../..", AppContext.BaseDirectory);
        var cache = Path.Combine(root, ".ai-work", "l226", "specs", Guid.NewGuid().ToString("N"));
        var unit = new BodyUnitEntry("compute", "WorkflowCompute", true) { Compute = new("Review", "Score", false, [], ["High"], ["score"]) };
        var value = mismatch == "value" ? JsonSerializer.SerializeToElement(80) : SemanticValueWire.Write(SemanticValue.Number(80));
        var reply = new BodyWorkerResponse("probe")
        {
            Evaluation = new(mismatch == "outcome" ? "state" : "computed")
            {
                Compute = new(mismatch == "outlet" ? "Low" : "High", [new(mismatch == "field" ? "amount" : "score", value)])
            }
        };
        var healthy = new BodyWorkerResponse("healthy")
        {
            Evaluation = new("computed") { Compute = new("High", [new("score", SemanticValueWire.Write(SemanticValue.Number(80)))]) }
        };
        var hello = JsonSerializer.Serialize(new BodyWorkerHello("hello", BodyWorkerMessages.ProtocolVersion, "fixture"), BodyWorkerMessages.Json);
        var script = $"printf '%s\\n' '{hello}'\nread -r line\n" +
            $"printf '%s\\n' '{JsonSerializer.Serialize(healthy, BodyWorkerMessages.Json)}'\nread -r line\n" +
            $"printf '%s\\n' '{JsonSerializer.Serialize(reply, BodyWorkerMessages.Json)}'\nread -r line";
        var options = new BodyWorkerOptions(string.Empty, cache) { Launch = new("/bin/sh", ["-c", script]), TimeoutMs = 10000 };
        await using var worker = new BodyWorkerSupervisor(options, new("fixture", [unit]));
        var request = new BodyWorkerRequest("healthy", "compute")
        {
            Unit = unit,
            Evaluation = new(unit.RequirementId, ImmutableDictionary.Create<string, JsonElement>())
        };
        (await worker.SendAsync(request)).Evaluation!.Outcome.ShouldEqual("computed");

        var result = await worker.SendAsync(request with { Id = "probe" });

        result.Evaluation!.Outcome.ShouldEqual("faulted");
        worker.ProcessId.ShouldBeNull();
    }
}
