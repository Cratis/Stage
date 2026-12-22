// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticRuntime;

public class when_admitting_command_handler_bodies : Specification
{
    string _directory = null!;
    SemanticExecutionPlan _plan = null!;
    SemanticRuntimeAdmission _admission = null!;

    async Task Establish()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"stage-handler-admission-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "Model.play");
        await File.WriteAllTextAsync(path, Model);
        var loaded = await SemanticModelLoader.LoadFromPathAsync(path);
        var entries = loaded.ImplementationRequirements.Select(requirement => new BodyUnitEntry(requirement.RequirementId, requirement.Role.ToString(), true));
        var bodies = SemanticBodyExecution.From(loaded, new(loaded.Plan.Revision.ToString(), [.. entries]), () => Substitute.For<IBodyWorkerClient>());
        _plan = loaded.Plan;
        _admission = new(_plan, bodies: bodies);
    }

    [Fact] void should_support_the_command_with_unconditional_productions() => Entry("Register").Status.ShouldEqual("supported");
    [Fact] void should_refuse_the_may_produce_command() => Entry("Choose").Status.ShouldEqual("unsupported");
    [Fact] void should_name_the_refusal() => Assert.Contains("STAGE-IMPL-002", Entry("Choose").Details!, StringComparison.Ordinal);

    SemanticAdmissionEntry Entry(string command)
    {
        var id = _plan.Commands.Values.Single(candidate => candidate.Name == command).Id.ToString();
        return _admission.Entries.Single(entry => entry.Artifact == id && entry.Kind == "command");
    }

    void Destroy() => Directory.Delete(_directory, true);

    const string Model = """
        module People
          feature Registration
            slice StateChange Registering
              command Register
                id Uuid identifier
                name String
                handler
                  ```csharp
                  return new Registered(context.Command.Name);
                  ```
                produces Registered
                  for id
              event Registered
                name String
            slice StateChange Choosing
              command Choose
                id Uuid identifier
                handler
                  may produce
                    Chosen for id
                  ```csharp
                  return new Chosen();
                  ```
              event Chosen
        """;
}
