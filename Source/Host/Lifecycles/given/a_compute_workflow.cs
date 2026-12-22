// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Lifecycles.for_LifecycleAdmission.given;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Host.Lifecycles.given;

static class a_compute_workflow
{
    internal const string Workflow = "Assess";
    internal const string Node = "Risk";

    const string _workflow = """
        workflow Assess
          for Invoice
          trigger Sent on InvoiceSent
            -> Risk
          compute Risk
            returns
              score Int
              reason String
            ```csharp
            return result.review(5, "late");
            ```
            review -> Review
            skip -> Skip
          action Review invokes Collection.Review
            score = Risk.score
          action Skip invokes TagInvoice
        """;

    const string _system = """
        system Collection
          ability Review
            score Int

        """;

    internal static async Task<LoadedSemanticModel> Load(bool fromEntry = false, Func<string, string>? change = null)
    {
        using var directory = new TemporarySource();
        var lifecycle = fromEntry ? a_lifecycle_source.Source.Replace("entering start Collect", "entering start Collect\n    entering start Assess", StringComparison.Ordinal) : a_lifecycle_source.Source;
        await File.WriteAllTextAsync(directory.Source, change is null ? $"{_system}\n{lifecycle}\n{_workflow}" : change($"{_system}\n{lifecycle}\n{_workflow}"));
        return await SemanticModelLoader.LoadFromPathAsync(directory.Source);
    }

    /// <summary>Lets the triggering event carry a note.</summary>
    internal static string WithEventNote(string source, string type) => source
        .Replace("        produces InvoiceSent\n          for invoiceId\n      event InvoiceSent\n", $"        note {type}\n        produces InvoiceSent\n          for invoiceId\n          note = note\n      event InvoiceSent\n        note {type}\n", StringComparison.Ordinal);

    internal static SemanticBodyExecution Bodies(LoadedSemanticModel loaded, Func<BodyEvaluationRequest, BodyEvaluation> answer)
    {
        var requirement = Assert.Single(loaded.ImplementationRequirements, candidate => candidate.Role == SemanticImplementationRole.WorkflowCompute);
        var node = loaded.Model.Application.Workflows.Single(workflow => workflow.Name == Workflow).Nodes.Single(candidate => candidate.Name == Node);
        var entry = new BodyUnitEntry(requirement.RequirementId, requirement.Role.ToString(), true)
        {
            BodySha256 = requirement.ContentHash,
            Compute = new(Workflow, Node, true, [], ["review", "skip"], [.. node.Returns.Select(field => new BodyComputeReturn(field.Name, field.Type))])
        };
        return SemanticBodyExecution.From(loaded, new(loaded.Plan.Revision.ToString(), [entry]), () => new ComputeWorker(answer));
    }

    internal static BodyEvaluation Reply(string outlet, params BodyComputeValue[] values) =>
        new("computed", Messages: []) { Compute = new(outlet, [.. values]) };

    internal static BodyComputeValue Field(string name, SemanticValue value) => new(name, SemanticValueWire.Write(value));

    sealed class ComputeWorker(Func<BodyEvaluationRequest, BodyEvaluation> answer) : IBodyWorkerClient
    {
        public Task<BodyUnitManifest> CompileAsync(string modelPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<BodyEvaluation> EvaluateAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<BodyEvaluation> ComputeAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default) => Task.FromResult(answer(request));
    }

    sealed class TemporarySource : IDisposable
    {
        readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("stage-compute-");

        public string Source => Path.Combine(_directory.FullName, "Model.play");

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
