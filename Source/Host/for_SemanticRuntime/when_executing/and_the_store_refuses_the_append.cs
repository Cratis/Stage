// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Chronicle.Connections;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticFactAppender.given;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

using CommandResult = Cratis.Chronicle.Contracts.Commands.CommandResult<Cratis.Chronicle.Contracts.Sequences.AppendManyResponse>;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_executing;

[PerFactSpecificationLifecycle]
public class and_the_store_refuses_the_append : Specification
{
    const string Source = """
        concept ProjectId : Uuid
        concept ProjectName : String
        module Projects
          feature Registration
            slice StateChange RegisterProject
              command RegisterProject
                projectId ProjectId identifier
                name ProjectName
                produces ProjectRegistered
                  for projectId
                  projectId = projectId
                produces ProjectNamed
                  for projectId
                  name = name
              event ProjectRegistered
                projectId ProjectId
              event ProjectNamed
                name ProjectName
        """;

    const string Project = "3fa85f64-5717-4562-b3fc-2c963f66afa6";

    readonly List<AppendManyForEventSourcesRequest> _requests = [];
    readonly a_publishing_kernel.PublicationWarnings _log = new();
    SemanticExecutionPlan _plan = null!;
    ISemanticRuntime _runtime = null!;
    AppendManyResponse _refusal = null!;
    ulong _tail = ulong.MaxValue;
    ulong _tailAfterRefusal = ulong.MaxValue;

    void Establish()
    {
        _plan = compiled_plan.From(Source);
        var connection = Substitute.For<IChronicleConnection, IChronicleServicesAccessor>();
        var services = Substitute.For<IServices>();
        ((IChronicleServicesAccessor)connection).Services.Returns(services);
        services.Sequences.TailSequenceNumber(Arg.Any<TailSequenceNumberRequest>()).Returns(_ =>
            QueryResult<EventSequenceTailResponse>.Success(Guid.Empty, new() { SequenceNumber = _tail }));
        services.Sequences.AppendManyForEventSources(Arg.Any<AppendManyForEventSourcesRequest>()).Returns(call =>
        {
            _requests.Add(call.Arg<AppendManyForEventSourcesRequest>());
            if (_requests.Count == 1)
            {
                _tail = _tailAfterRefusal;
                return CommandResult.Success(Guid.Empty, _refusal);
            }

            return CommandResult.Success(Guid.Empty, new() { IsSuccess = true });
        });
        var store = Substitute.For<IEventStore>();
        store.Name.Returns(new EventStoreName("stage-specs"));
        store.Connection.Returns(connection);
        var client = Substitute.For<IChronicleClient>();
        client.GetEventStore(Arg.Any<EventStoreName>()).Returns(store);
        _runtime = SemanticRuntimeHosting.Create(_plan, new SemanticFactAppender(client, new StageEventStoreName("stage-specs"), _plan, _log));
    }

    [Fact]
    async Task should_refuse_only_that_command_and_keep_none_of_its_events()
    {
        _refusal = Refusal("The event could not be prepared.");

        var refused = await Execute();
        var next = await Execute();

        _requests[0].Events.Count().ShouldEqual(2);
        refused.ShouldBeOfExactType<SemanticUnsupported>();
        refused.World.Facts.ShouldBeEmpty();
        ((ISemanticRuntimeStatus)_runtime).FaultReason.ShouldBeNull();
        next.ShouldBeOfExactType<SemanticAccepted>();
        next.World.Facts.Length.ShouldEqual(2);
    }

    [Theory]
    [InlineData("AppendOutcomeUnknown")]
    [InlineData("EffectReceiptUnsettled")]
    [InlineData("The event could not be prepared.", "AppendOutcomeUnknown")]
    [InlineData]
    async Task should_fault_when_the_outcome_is_unknown(params string[] errors)
    {
        _refusal = Refusal(errors);

        await ShouldFault();
    }

    [Fact]
    async Task should_fault_when_the_event_log_moved()
    {
        _refusal = Refusal("The event could not be prepared.");
        _tailAfterRefusal = 0;

        await ShouldFault();
    }

    [Fact]
    async Task should_not_repeat_the_text_of_the_error()
    {
        _refusal = Refusal($"The event for '{Project}' could not be prepared.");
        _tailAfterRefusal = 0;

        await ShouldFault();

        _log.Warnings.ShouldContainOnly("Chronicle refused an event-log append with 1 error(s).");
        ((ISemanticRuntimeStatus)_runtime).FaultReason!.Contains(Project, StringComparison.Ordinal).ShouldBeFalse();
    }

    static AppendManyResponse Refusal(params string[] errors) => new() { HasErrors = errors.Length > 0, Errors = errors };

    async Task ShouldFault()
    {
        (await Execute()).ShouldBeOfExactType<SemanticUnsupported>();
        ((ISemanticRuntimeStatus)_runtime).FaultReason.ShouldNotBeNull();
        (await Execute()).ShouldBeOfExactType<SemanticUnsupported>();
        _requests.Count.ShouldEqual(1);
    }

    Task<SemanticExecutionResult> Execute() => _runtime.Execute(
        _plan.Commands.Values.Single(),
        new Dictionary<string, JsonElement>
        {
            ["projectId"] = JsonSerializer.SerializeToElement(Project),
            ["name"] = JsonSerializer.SerializeToElement("Screenplay")
        },
        new ClaimsPrincipal(),
        new(DateTimeOffset.UtcNow, "subject", "name", "user"),
        false);
}
