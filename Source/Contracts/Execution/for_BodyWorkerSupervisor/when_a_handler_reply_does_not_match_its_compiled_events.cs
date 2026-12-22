// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Execution.for_BodyWorkerSupervisor;

public class when_a_handler_reply_does_not_match_its_compiled_events : Specification
{
    static readonly SemanticId _expectedProperty = SemanticId.Create(SemanticKind.Property, "expected");
    static readonly SemanticId _otherProperty = SemanticId.Create(SemanticKind.Property, "other");
    static readonly SemanticValue _first = SemanticValue.Composite([new(_expectedProperty, SemanticValue.Text("first"))]);
    static readonly SemanticValue _second = SemanticValue.Composite([new(_otherProperty, SemanticValue.Text("second"))]);

    [Theory]
    [InlineData("empty")]
    [InlineData("too-few")]
    [InlineData("too-many")]
    [InlineData("wrong-order")]
    [InlineData("wrong-id")]
    [InlineData("missing-id")]
    [InlineData("extra-id")]
    [InlineData("duplicate-id")]
    async Task should_reject_the_reply_and_discard_the_worker(string mismatch)
    {
        var (result, processId) = await ReplyWith(Payload(mismatch), hasCompiledShape: true);
        result.Outcome.ShouldEqual("faulted");
        Assert.StartsWith(BodyDiagnostics.WorkerFailed, result.Diagnostic, StringComparison.Ordinal);
        processId.ShouldBeNull();
    }

    [Theory]
    [InlineData(true, "matching")]
    [InlineData(false, "empty")]
    [InlineData(false, "wrong-id")]
    async Task should_accept_valid_replies_or_use_wire_validation_when_shape_metadata_is_absent(bool hasCompiledShape, string payload)
    {
        var (result, processId) = await ReplyWith(Payload(payload), hasCompiledShape);
        result.Outcome.ShouldEqual("produced");
        processId.ShouldNotBeNull();
    }

    [Fact]
    async Task should_check_the_reply_against_the_dispatched_unit_rather_than_the_manifest()
    {
        var (result, processId) = await ReplyWith(Payload("wrong-id"), hasCompiledShape: true, manifestHasShape: false);
        result.Outcome.ShouldEqual("faulted");
        processId.ShouldBeNull();
    }

    static SemanticValue Payload(string mismatch) => SemanticValue.Array(mismatch switch
    {
        "empty" => [],
        "too-few" => [_first],
        "too-many" => [_first, _second, _second],
        "wrong-order" => [_second, _first],
        "wrong-id" => [_second, _second],
        "missing-id" => [SemanticValue.Composite([]), _second],
        "extra-id" => [SemanticValue.Composite([new(_expectedProperty, SemanticValue.Text("first")), new(_otherProperty, SemanticValue.Text("extra"))]), _second],
        "duplicate-id" => [SemanticValue.Composite([new(_expectedProperty, SemanticValue.Text("first")), new(_expectedProperty, SemanticValue.Text("again"))]), _second],
        _ => [_first, _second]
    });

    static async Task<(BodyEvaluation Result, int? ProcessId)> ReplyWith(SemanticValue payload, bool hasCompiledShape, bool? manifestHasShape = null)
    {
        var root = Path.GetFullPath("../../../../..", AppContext.BaseDirectory);
        var cache = Path.Combine(root, ".ai-work", "1472", "specs", Guid.NewGuid().ToString("N"));
        var unit = new BodyUnitEntry("handler", "CommandHandler", true)
        {
            ProducedEvents = hasCompiledShape ? [new("Fixture.First", [_expectedProperty.ToString()]), new("Fixture.Second", [_otherProperty.ToString()])] : []
        };
        var listed = unit with { ProducedEvents = (manifestHasShape ?? hasCompiledShape) ? unit.ProducedEvents : [] };
        var response = new BodyWorkerResponse("probe") { Evaluation = new("produced", SemanticValueWire.Write(payload)) };
        var hello = JsonSerializer.Serialize(new BodyWorkerHello("hello", BodyWorkerMessages.ProtocolVersion, "fixture"), BodyWorkerMessages.Json);
        var script = $"printf '%s\\n' '{hello}'\nread -r line\nprintf '%s\\n' '{JsonSerializer.Serialize(response, BodyWorkerMessages.Json)}'\nread -r another";
        await using var worker = new BodyWorkerSupervisor(new(string.Empty, cache) { Launch = new("/bin/sh", ["-c", script]), TimeoutMs = 10000 }, new("fixture", [listed]));
        var result = await worker.SendAsync(new("probe", "handle") { Unit = unit, Evaluation = new(unit.RequirementId, []) });
        return (result.Evaluation!, worker.ProcessId);
    }
}
