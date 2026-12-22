// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_command_handler_bodies : Specification
{
    [Theory]
    [InlineData("expected", SemanticSpecificationOutcome.Passed, 1)]
    [InlineData("other", SemanticSpecificationOutcome.Failed, 1)]
    [InlineData("unknown", SemanticSpecificationOutcome.Unsupported, 0)]
    [InlineData("missing", SemanticSpecificationOutcome.Unsupported, 0)]
    [InlineData("faulted", SemanticSpecificationOutcome.Unsupported, 0)]
    public async Task should_judge_the_events_the_body_returned(string reply, SemanticSpecificationOutcome outcome, int appended)
    {
        var loaded = await Load();
        var requirement = Assert.Single(loaded.ImplementationRequirements);
        var property = loaded.Plan.Events.Values.Single().Properties.Single().Id;
        var other = loaded.Plan.Commands.Values.Single().Properties[0].Id;
        ImmutableArray<SemanticPropertyValue> values = reply switch
        {
            "unknown" => [new(property, SemanticValue.Text("Ada")), new(other, SemanticValue.Text("Ada"))],
            "missing" => [],
            "other" => [new(property, SemanticValue.Text("Grace"))],
            _ => [new(property, SemanticValue.Text("Ada"))]
        };
        var verdict = reply == "faulted"
            ? new BodyEvaluation("faulted")
            : new BodyEvaluation("produced", SemanticValueWire.Write(SemanticValue.Array([SemanticValue.Composite(values)])));
        var worker = new HandlerWorker(verdict);
        var manifest = new BodyUnitManifest("revision", [new(requirement.RequirementId, requirement.Role.ToString(), true) { BodySha256 = requirement.ContentHash }]);
        await using var bodies = SemanticBodyExecution.From(loaded, manifest, () => worker);
        var facts = -1;
        var executor = new SemanticSpecificationExecutor { ObserveWorldFacts = (_, count) => facts = count };

        var report = await executor.Run(loaded.Plan, new([loaded.Plan.Specifications.Values.Single().Id]), new() { BodyExecution = bodies });

        var result = Assert.Single(report.Results);
        Assert.True(result.Outcome == outcome, result.Unsupported?.Details ?? string.Join(';', result.Failures));
        facts.ShouldEqual(appended);
    }

    static async Task<LoadedSemanticModel> Load()
    {
        const string source = """
            module People
              feature Registration
                slice StateChange Registering
                  command Register
                    id String identifier
                    name String
                    handler
                      ```csharp
                      return new Registered(context.Command.Name);
                      ```
                    produces Registered
                      for id
                  event Registered
                    name String
                  specification RegisteringSomeone
                    when Register
                      id = "one"
                      name = "Ada"
                    then Registered
                      name = "Ada"
            """;
        var directory = Path.Combine(Path.GetTempPath(), $"stage-handler-specification-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "Model.play");
        await File.WriteAllTextAsync(path, source);
        try
        {
            return await SemanticModelLoader.LoadFromPathAsync(path);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    sealed class HandlerWorker(BodyEvaluation verdict) : IBodyWorkerClient
    {
        public Task<BodyUnitManifest> CompileAsync(string modelPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<BodyEvaluation> EvaluateAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<BodyEvaluation> HandleAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default) => Task.FromResult(verdict);
    }
}
