// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Execution.for_BodyUnitCompiler.given;
using Cratis.Stage.Rendering.Cratis.Execution.for_BodyWorkerSupervisor.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Execution.for_BodyWorkerSupervisor;

public class when_executing_workflow_compute : Specification
{
    const string Risk = "if (context.Trigger.Score < 0) return null; " +
        "return result.High(context.Trigger.Score + (context.Subject?.Score ?? 0), null, global::InvoiceModel.Common.Status.High);";

    [Fact]
    async Task should_return_the_same_outlet_and_values_and_fault_on_a_null_answer_or_a_wrong_role()
    {
        using var fixture = new a_real_worker();
        var path = Path.Combine(fixture.CacheDirectory, "Model.play");
        await File.WriteAllTextAsync(path, a_compute_model.Source(Risk));
        var loaded = await SemanticModelLoader.LoadFromPathAsync(path, null, "InvoiceModel");
        var manifest = BodyUnitCompiler.Compile(loaded, fixture.CacheDirectory);
        var entry = Assert.Single(manifest.Entries, unit => unit.Role == nameof(SemanticImplementationRole.WorkflowCompute));
        Assert.True(entry.Admitted, entry.DiagnosticMessage);
        var options = new BodyWorkerOptions(fixture.WorkerPath, fixture.CacheDirectory) { TimeoutMs = 10000, HeapLimitMb = 96 };
        await using var worker = new BodyWorkerSupervisor(options, manifest);
        await using var provider = new ScreenplayBodyExecutionProvider(manifest, worker);
        var requirement = loaded.ImplementationRequirements.Single(requirement => requirement.RequirementId == entry.RequirementId);
        var body = new SemanticImplementationBody(requirement, loaded.ImplementationContents[entry.RequirementId]);
        var triggerScore = loaded.Plan.Events.Values.Single(item => item.Name == "InvoiceScored").Properties.Single().Id;
        var subjectScore = loaded.Plan.ReadModels.Values.Single().Properties.Single(property => property.Name == "score").Id;
        var subjectId = loaded.Plan.ReadModels.Values.Single().Properties.Single(property => property.Name == "invoiceId").Id;
        var subject = new SemanticCompositeValue([
            new(subjectScore, SemanticValue.Number(7)), new(subjectId, SemanticValue.Text("3fa85f64-5717-4562-b3fc-2c963f66afa6"))]);
        var context = new SemanticComputeContext(
            "Collect",
            "Risk",
            subject,
            null,
            new([new(triggerScore, SemanticValue.Number(5))]),
            ImmutableDictionary.Create<string, ImmutableArray<SemanticAbilityFieldValue>>(),
            null,
            null);

        var first = await provider.ComputeAsync(body, context, CancellationToken.None);
        var second = await provider.ComputeAsync(body, context, CancellationToken.None);
        first.Outlet.ShouldEqual("High");
        Assert.Equal<SemanticAbilityFieldValue>(
            [new("score", SemanticValue.Number(12)), new("note", SemanticValue.Null), new("status", SemanticValue.Text("high"))], first.Returned);
        second.Outlet.ShouldEqual(first.Outlet);
        Assert.Equal<SemanticAbilityFieldValue>(first.Returned, second.Returned);
        var missing = await provider.ComputeAsync(
            body, context with { Trigger = new([new(triggerScore, SemanticValue.Number(-1))]) }, CancellationToken.None);
        missing.Outlet.ShouldBeNull();
        missing.Diagnostic.ShouldNotBeNull();

        // Reuse the same process to check that the evaluation route cannot dispatch a compute unit.
        (await worker.EvaluateAsync(new(entry.RequirementId, ImmutableDictionary.Create<string, JsonElement>()))).Outcome.ShouldEqual("faulted");
    }

    [Fact]
    async Task should_enforce_the_same_wall_time_and_memory_limits_on_compute()
    {
        using var fixture = new a_real_worker();
        var loop = fixture.StressCompute("while (true) { }");
        var allocate = fixture.StressCompute("var values = new System.Collections.Generic.List<byte[]>(); " +
            "while (true) values.Add(new byte[1024 * 1024]);");
        await using var worker = fixture.Create(timeout: 5000);
        foreach (var (unit, outcome) in new[] { (loop, "exceeded-time"), (allocate, "exceeded-memory") })
        {
            var response = await worker.SendAsync(fixture.Request(unit) with { Kind = "compute" });
            response.Evaluation!.Outcome.ShouldEqual(outcome);
            worker.ProcessId.ShouldBeNull();
        }
    }
}
#endif
