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
    [InlineData("text for Int")]
    [InlineData("required null")]
    [InlineData("nested null")]
    [InlineData("missing field")]
    [InlineData("extra field")]
    async Task should_fault_and_discard_the_worker(string mismatch)
    {
        var root = Path.GetFullPath("../../../../..", AppContext.BaseDirectory);
        var cache = Path.Combine(root, ".ai-work", "l226", "specs", Guid.NewGuid().ToString("N"));
        var money = SemanticId.Create(SemanticKind.CompositeType, "money");
        var currency = SemanticId.Create(SemanticKind.Property, "currency");
        var shape = new BodyComputeShape(
            "Review",
            "Score",
            false,
            [],
            ["High"],
            [new("score", SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.WholeNumber)), new("money", SemanticTypeReference.ForCompositeType(money))])
        {
            Composites = ImmutableDictionary<string, ImmutableDictionary<string, SemanticTypeReference>>.Empty.Add(
                money.ToString(),
                ImmutableDictionary<string, SemanticTypeReference>.Empty.Add(currency.ToString(), SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Text)))
        };
        var unit = new BodyUnitEntry("compute", "WorkflowCompute", true) { Compute = shape };
        var score = new BodyComputeValue("score", SemanticValueWire.Write(SemanticValue.Number(80)));
        var amount = new BodyComputeValue("money", SemanticValueWire.Write(SemanticValue.Composite([new(currency, SemanticValue.Text("EUR"))])));
        ImmutableArray<BodyComputeValue> fields = mismatch switch
        {
            "field" => [score with { Name = "amount" }, amount],
            "value" => [score with { Value = JsonSerializer.SerializeToElement(80) }, amount],
            "text for Int" => [score with { Value = SemanticValueWire.Write(SemanticValue.Text("80")) }, amount],
            "required null" => [score with { Value = SemanticValueWire.Write(SemanticValue.Null) }, amount],
            "nested null" => [score, amount with { Value = SemanticValueWire.Write(SemanticValue.Composite([new(currency, SemanticValue.Null)])) }],
            "missing field" => [score],
            "extra field" => [score, amount, score with { Name = "extra" }],
            _ => [score, amount]
        };
        var reply = new BodyWorkerResponse("probe")
        {
            Evaluation = new(mismatch == "outcome" ? "state" : "computed") { Compute = new(mismatch == "outlet" ? "Low" : "High", fields) }
        };
        var healthy = new BodyWorkerResponse("healthy")
        {
            Evaluation = new("computed") { Compute = new("High", [score, amount]) }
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
