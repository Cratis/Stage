// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Execution.for_BodyUnitCompiler.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Execution.for_BodyUnitCompiler;

public class when_admitting_compute_units : Specification
{
    [Theory]
    [InlineData("return result.High(80, null, global::InvoiceModel.Common.Status.High);", false, true, null)]
    [InlineData("return new { score = 80, note = null, status = global::InvoiceModel.Common.Status.High };", true, true, null)]
    [InlineData(
        "return result.High(System.IO.File.Exists(\"local\") ? 80 : 0, null, global::InvoiceModel.Common.Status.High);",
        false,
        false,
        "STAGE-ESM-022")]
    [InlineData("return result.High(80, status: global::InvoiceModel.Common.Status.High);", false, false, "STAGE-ESM-019")]
    [InlineData("return result.low(10, null, global::InvoiceModel.Common.Status.Low);", false, true, null)]
    [InlineData("return new Answer(null);", false, false, "STAGE-ESM-019")]
    [InlineData("return new { score = 80, status = global::InvoiceModel.Common.Status.High };", true, false, "STAGE-ESM-021")]
    [InlineData("return new { score = 80, note = null, status = global::InvoiceModel.Common.Status.High };", false, false, "STAGE-ESM-022")]
    void should_admit_only_an_answer_of_the_declared_shape(string body, bool next, bool admitted, string? diagnostic)
    {
        var unit = Compile(validation_body_model.Load(a_compute_model.Source(body, next)));
        Assert.True(unit.Admitted == admitted, unit.DiagnosticMessage);
        unit.DiagnosticCode.ShouldEqual(diagnostic);
    }

    [Theory]
    [InlineData("class", "class")]
    [InlineData("Answer", "answer")]
    [InlineData("Outlets", "outlets")]
    void should_keep_authored_names_that_collide_with_generated_or_reserved_ones(string outlet, string field)
    {
        var source = a_compute_model.Source($"return result.@{outlet}(@{field}: 80, note: null, status: global::InvoiceModel.Common.Status.High);")
            .Replace("High -> Tag", $"{outlet} -> Tag", StringComparison.Ordinal)
            .Replace("      score Int\n      note", $"      {field} Int\n      note", StringComparison.Ordinal);

        var unit = Compile(validation_body_model.Load(source));

        Assert.True(unit.Admitted, unit.DiagnosticMessage);
        unit.DiagnosticCode.ShouldBeNull();
    }

    [Fact]
    void should_refuse_a_collection_return_during_admission()
    {
        var source = a_compute_model.Source("return result.High(new[] { 80L }, null, global::InvoiceModel.Common.Status.High);")
            .Replace("      score Int\n      note", "      score Int[]\n      note", StringComparison.Ordinal);

        var unit = Compile(validation_body_model.Load(source));

        unit.DiagnosticCode.ShouldEqual("STAGE-ESM-021");
        Assert.Contains("collection field 'score'", unit.DiagnosticMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not-an-identifier", false)]
    [InlineData("e\u0301", false)]
    [InlineData("sco\u200Dre", true)]
    void should_refuse_names_csharp_cannot_preserve(string field, bool append)
    {
        var loaded = validation_body_model.Load(a_compute_model.Source("return null;"));
        var descriptor = Assert.Single(loaded.TypedContextDescriptors, item => item.Compute is not null);
        var result = descriptor.Compute!;
        var changed = result.Returns[0] with { Name = field };
        var returns = append ? result.Returns.Add(changed) : result.Returns.SetItem(0, changed);
        var changedDescriptor = descriptor with { Compute = result with { Returns = returns } };
        var unit = Compile(loaded with { TypedContextDescriptors = loaded.TypedContextDescriptors.Replace(descriptor, changedDescriptor) });

        unit.Admitted.ShouldBeFalse();
        unit.DiagnosticCode.ShouldEqual("STAGE-ESM-021");
    }

    [Theory]
    [InlineData(0, true, 1, false)]
    [InlineData(1, false, 1, false)]
    [InlineData(2, false, 2, true)]
    [InlineData(1, true, 1, true)]
    [InlineData(1, true, 2, true)]
    void should_refuse_only_an_ambiguous_or_conditionally_missing_event_context(int events, bool scheduled, int descriptors, bool refused)
    {
        var compute = new SemanticWorkflowNode("Risk", SemanticWorkflowNodeKind.Compute);
        var nodes = Enumerable.Range(0, events).Select(index => new SemanticWorkflowNode($"Event{index}", SemanticWorkflowNodeKind.Trigger)
        {
            Event = SemanticId.Create(SemanticKind.EventContract, $"event-{index}"),
            TriggerKind = SemanticWorkflowTriggerKind.Event
        }).Append(compute);
        if (scheduled)
        {
            nodes = nodes.Append(new("Scheduled", SemanticWorkflowNodeKind.Trigger) { TriggerKind = SemanticWorkflowTriggerKind.Schedule });
        }

        var workflow = new SemanticWorkflow("Collect", default, [.. nodes], []);

        var reason = WorkflowComputeAdmission.TriggerRefusal(workflow, compute, descriptors);

        (reason is not null).ShouldEqual(refused);
        if (events == 1 && scheduled) Assert.Contains("mixed with a non-event trigger", reason, StringComparison.Ordinal);
    }

    static BodyUnitEntry Compile(LoadedSemanticModel loaded)
    {
        var cache = Path.Combine(AppContext.BaseDirectory, "body-unit-cache", Guid.NewGuid().ToString("N"));
        try
        {
            return Assert.Single(BodyUnitCompiler.Compile(loaded, cache).Entries, unit => unit.Role == nameof(SemanticImplementationRole.WorkflowCompute));
        }
        finally
        {
            if (Directory.Exists(cache)) Directory.Delete(cache, recursive: true);
        }
    }
}
