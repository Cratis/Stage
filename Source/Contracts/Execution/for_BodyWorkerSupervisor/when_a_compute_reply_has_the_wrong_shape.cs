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
    [InlineData("fractional Int")]
    [InlineData("Int out of range")]
    [InlineData("undeclared enum value")]
    [InlineData("missing member")]
    [InlineData("extra member")]
    [InlineData("text that is not normalized")]
    async Task should_fault_and_discard_the_worker(string mismatch)
    {
        var root = Path.GetFullPath("../../../../..", AppContext.BaseDirectory);
        var cache = Path.Combine(root, ".ai-work", "l226", "specs", Guid.NewGuid().ToString("N"));
        var money = SemanticId.Create(SemanticKind.CompositeType, "money");
        var currency = SemanticId.Create(SemanticKind.Property, "currency");
        var status = SemanticId.Create(SemanticKind.Concept, "status");
        var shape = new BodyComputeShape(
            "Review",
            "Score",
            false,
            [],
            ["High"],
            [new("score", SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.WholeNumber)), new("money", SemanticTypeReference.ForCompositeType(money)), new("status", SemanticTypeReference.ForConcept(status))])
        {
            Concepts = ImmutableDictionary<string, BodyComputeConcept>.Empty.Add(status.ToString(), new(SemanticPrimitiveType.Text, ["open"])),
            Composites = ImmutableDictionary<string, ImmutableDictionary<string, SemanticTypeReference>>.Empty.Add(
                money.ToString(),
                ImmutableDictionary<string, SemanticTypeReference>.Empty.Add(currency.ToString(), SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Text)))
        };
        var unit = new BodyUnitEntry("compute", "WorkflowCompute", true) { Compute = shape };
        ImmutableArray<BodyComputeValue> valid = [Field("score", SemanticValue.Number(80)), Money((currency, SemanticValue.Text("EUR"))), Field("status", SemanticValue.Text("open"))];
        var fields = mismatch switch
        {
            "field" => valid.SetItem(0, valid[0] with { Name = "amount" }),
            "value" => valid.SetItem(0, valid[0] with { Value = JsonSerializer.SerializeToElement(80) }),
            "text for Int" => valid.SetItem(0, Field("score", SemanticValue.Text("80"))),
            "fractional Int" => valid.SetItem(0, Field("score", SemanticValue.Number(80.5m))),
            "Int out of range" => valid.SetItem(0, Field("score", SemanticValue.Number(int.MaxValue + 1m))),
            "required null" => valid.SetItem(0, Field("score", SemanticValue.Null)),
            "nested null" => valid.SetItem(1, Money((currency, SemanticValue.Null))),
            "missing member" => valid.SetItem(1, Money()),
            "extra member" => valid.SetItem(1, Money((currency, SemanticValue.Text("EUR")), (SemanticId.Create(SemanticKind.Property, "note"), SemanticValue.Text("extra")))),
            "text that is not normalized" => valid.SetItem(1, Money((currency, SemanticValue.Text("e\u0301")))),
            "undeclared enum value" => valid.SetItem(2, Field("status", SemanticValue.Text("closed"))),
            "missing field" => valid.RemoveAt(2),
            "extra field" => valid.Add(Field("extra", SemanticValue.Number(80))),
            _ => valid
        };
        var reply = new BodyWorkerResponse("probe")
        {
            Evaluation = new(mismatch == "outcome" ? "state" : "computed") { Compute = new(mismatch == "outlet" ? "Low" : "High", fields) }
        };
        var healthy = new BodyWorkerResponse("healthy")
        {
            Evaluation = new("computed") { Compute = new("High", valid) }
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

    static BodyComputeValue Field(string name, SemanticValue value) => new(name, SemanticValueWire.Write(value));

    static BodyComputeValue Money(params (SemanticId Property, SemanticValue Value)[] members) =>
        Field("money", SemanticValue.Composite([.. members.Select(member => new SemanticPropertyValue(member.Property, member.Value))]));
}
