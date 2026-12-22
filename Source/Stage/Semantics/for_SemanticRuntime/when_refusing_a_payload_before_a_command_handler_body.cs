// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticRuntime;

public class when_refusing_a_payload_before_a_command_handler_body : Specification
{
    [Theory]
    [InlineData("""{ "id": "one", "name": "Ada" }""", true, null, 1)]
    [InlineData("""{ "id": "one", "name": "Ada", "extra": 1 }""", true, SemanticRejectionCategory.Contract, 0)]
    [InlineData("""{ "id": "one", "name": "Ada", "Name": "Grace" }""", true, SemanticRejectionCategory.Contract, 0)]
    [InlineData("""{ "id": "one", "name": "Ada", "extra": 1 }""", false, SemanticRejectionCategory.Unauthorized, 0)]
    public async Task should_run_the_body_only_for_an_accepted_payload(string payload, bool authorized, SemanticRejectionCategory? rejection, int calls)
    {
        var loaded = await Load();
        var requirement = loaded.ImplementationRequirements.Single();
        var worker = new HandlerWorker(new("faulted"));
        var manifest = new BodyUnitManifest("revision", [new(requirement.RequirementId, requirement.Role.ToString(), true) { BodySha256 = requirement.ContentHash }]);
        var bodies = SemanticBodyExecution.From(loaded, manifest, () => worker);
        var appender = Substitute.For<IAppendSemanticFacts, ISemanticFactTail>();
        ((ISemanticFactTail)appender).Tail().Returns(ulong.MaxValue);
        using var runtime = (SemanticRuntime)SemanticRuntimeHosting.Create(loaded.Plan, appender, SemanticWorld.Empty, bodies);
        var principal = authorized ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Member")], "test")) : new ClaimsPrincipal();

        var result = await runtime.Execute(loaded.Plan.Commands.Values.Single(), JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(payload)!, principal, new(DateTimeOffset.UnixEpoch, "owner", "Owner", "owner"), false);

        Assert.Equal(rejection, (result as SemanticRejected)?.Category);
        worker.Calls.ShouldEqual(calls);
        await appender.DidNotReceive().Append(Arg.Any<IReadOnlyList<SemanticFact>>(), Arg.Any<SemanticCommandOccurrence>());
    }

    static async Task<LoadedSemanticModel> Load()
    {
        const string source = """
            policy IsMember
              require role "Member"
            module People
              feature Registration
                slice StateChange Registering
                  command Register
                    id String identifier
                    name String?
                    authorize IsMember
                    handler
                      ```csharp
                      return new Registered();
                      ```
                    produces Registered
                      for id
                  event Registered
            """;
        var directory = Path.Combine(Path.GetTempPath(), $"stage-handler-payload-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "Model.play");
            await File.WriteAllTextAsync(path, source);
            return await SemanticModelLoader.LoadFromPathAsync(path);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    sealed class HandlerWorker(BodyEvaluation verdict) : IBodyWorkerClient
    {
        public int Calls { get; private set; }
        public Task<BodyUnitManifest> CompileAsync(string modelPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<BodyEvaluation> EvaluateAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<BodyEvaluation> HandleAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(verdict);
        }
    }
}
