// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime;

public class when_executing_command_handler_bodies : Specification
{
    readonly List<SemanticFact> _appended = [];
    string _directory = null!;
    LoadedSemanticModel _loaded = null!;
    SemanticBodyExecution _bodies = null!;
    SemanticExecutionResult _unauthorized = null!;
    SemanticExecutionResult _invalid = null!;
    SemanticExecutionResult _failed = null!;
    SemanticExecutionResult _inline = null!;
    SemanticExecutionResult _fromFile = null!;
    int _appendedBeforeSuccess;

    async Task Establish()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"stage-handler-worker-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_directory, "Handlers"));
        var path = Path.Combine(_directory, "Model.play");
        await File.WriteAllTextAsync(path, Model);
        await File.WriteAllTextAsync(Path.Combine(_directory, "Handlers", "Note.cs"), "return new Noted(context.Command.Name + \"!\");");
        _loaded = await SemanticModelLoader.LoadFromPathAsync(path);
        var notes = new List<SemanticModelLoadDiagnostic>();
        var settings = new SemanticBodyWorkerOptions(true, Path.Combine(AppContext.BaseDirectory, "bodyworker", "Cratis.Stage.BodyWorker.dll"))
        {
            CacheDirectory = Path.Combine(_directory, "cache"),
            CallTimeoutMilliseconds = 30000
        };
        _bodies = (await SemanticBodyWorkerHosting.Start(_loaded, path, settings, notes))!;
        Assert.True(_bodies is not null, string.Join(';', notes.Select(note => note.Message)));
    }

    async Task Because()
    {
        var appender = Substitute.For<IAppendSemanticFacts, ISemanticFactTail>();
        var tail = ulong.MaxValue;
        ((ISemanticFactTail)appender).Tail().Returns(_ => tail);
        appender.Append(Arg.Any<IReadOnlyList<SemanticFact>>(), Arg.Any<SemanticCommandOccurrence>()).Returns(call =>
        {
            _appended.AddRange(call.Arg<IReadOnlyList<SemanticFact>>());
            tail = unchecked(tail + 1);
            return Task.CompletedTask;
        });
        var runtime = SemanticRuntimeHosting.Create(_loaded.Plan, appender, SemanticWorld.Empty, _bodies);
        using var lifetime = (IDisposable)runtime;
        var member = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Member")], "test"));

        // The inline body throws for any name but "Ada", so a refusal other than unsupported proves it never ran.
        _unauthorized = await Execute(runtime, "Register", "Grace", new ClaimsPrincipal());
        _invalid = await Execute(runtime, "Register", string.Empty, member);
        _failed = await Execute(runtime, "Register", "Grace", member);
        _appendedBeforeSuccess = _appended.Count;
        _inline = await Execute(runtime, "Register", "Ada", member);
        _fromFile = await Execute(runtime, "Note", "Ada", member);
    }

    [Fact] void should_reject_the_unauthorized_command_before_the_body() => Assert.IsType<SemanticRejected>(_unauthorized).Category.ShouldEqual(SemanticRejectionCategory.Unauthorized);
    [Fact] void should_reject_the_invalid_command_before_the_body() => Assert.IsType<SemanticRejected>(_invalid);
    [Fact] void should_report_the_failing_body_as_unsupported() => Assert.IsType<SemanticUnsupported>(_failed);
    [Fact] void should_append_nothing_for_refused_and_failed_commands() => _appendedBeforeSuccess.ShouldEqual(0);
    [Fact] void should_serve_the_next_command() => Assert.IsType<SemanticAccepted>(_inline);
    [Fact] void should_accept_the_command_with_a_file_body() => Assert.IsType<SemanticAccepted>(_fromFile);
    [Fact] void should_append_one_event_for_each_accepted_command() => _appended.Count.ShouldEqual(2);
    [Fact] void should_append_what_the_inline_body_returned() => Assert.Single(_appended[0].Values).Value.ShouldEqual(SemanticValue.Text("ADA"));
    [Fact] void should_append_what_the_file_body_returned() => Assert.Single(_appended[1].Values).Value.ShouldEqual(SemanticValue.Text("Ada!"));

    Task<SemanticExecutionResult> Execute(ISemanticRuntime runtime, string command, string name, ClaimsPrincipal principal) => runtime.Execute(
        _loaded.Plan.Commands.Values.Single(candidate => candidate.Name == command),
        new Dictionary<string, JsonElement>
        {
            ["id"] = JsonSerializer.SerializeToElement("3fa85f64-5717-4562-b3fc-2c963f66afa6"),
            ["name"] = JsonSerializer.SerializeToElement(name)
        },
        principal,
        new(DateTimeOffset.UnixEpoch, "owner", "Owner", "owner"),
        false);

    void Destroy() => Directory.Delete(_directory, true);

    const string Model = """
        policy Member
          require role "Member"
        module People
          feature Registration
            slice StateChange Registering
              command Register
                id Uuid identifier
                name String
                authorize Member
                validate
                  name not empty message "A name is required"
                handler
                  ```csharp
                  if (context.Command.Name != "Ada") throw new System.InvalidOperationException("unknown");
                  return new Registered(context.Command.Name.ToUpperInvariant());
                  ```
                produces Registered
                  for id
              event Registered
                name String
            slice StateChange Noting
              command Note
                id Uuid identifier
                name String
                authorize Member
                handler
                  file Handlers/Note.cs
                produces Noted
                  for id
              event Noted
                name String
        """;
}
