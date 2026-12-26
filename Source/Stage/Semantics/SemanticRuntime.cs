// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json;
using Cratis.DependencyInjection;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Runtime;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Maintains the isolated semantic world for one Stage session.
/// </summary>
[IgnoreConvention]
internal sealed partial class SemanticRuntime : ISemanticRuntime, ISemanticForeignFacts, ISemanticRuntimeStatus, ISemanticGraphs, IDisposable
{
    readonly IAppendSemanticFacts _appender;
    readonly SemaphoreSlim _gate = new(1, 1);
    readonly SemanticEvaluator _evaluator;
    readonly SemanticBodyExecution? _bodies;
    SemanticWorld _world = SemanticWorld.Empty;
    Func<SemanticRebuiltWorld>? _worldProvider;
    ulong _knownTail;
    string? _readFailure;

    internal SemanticRuntime(SemanticExecutionPlan plan, IAppendSemanticFacts appender, SemanticWorld? world = null, SemanticBodyExecution? bodies = null)
    {
        _bodies = bodies;
        _evaluator = bodies is null ? new() : new(bodies, bodies.Bodies);
        Plan = plan;
        _personalData = new(plan);
        _appender = appender;
        _world = world ?? SemanticWorld.Empty;

        // Rebuild admits only a contiguous history from sequence zero through the captured tail.
        _knownTail = _world.Facts.Length == 0 ? ulong.MaxValue : (ulong)_world.Facts.Length - 1;
    }

    internal SemanticRuntime(SemanticExecutionPlan plan, IAppendSemanticFacts appender, Func<SemanticWorld> world, SemanticBodyExecution? bodies = null) : this(plan, appender, bodies: bodies)
    {
        _worldProvider = () => SemanticRebuiltWorld.FromFacts(world());
    }

    internal SemanticRuntime(SemanticExecutionPlan plan, IAppendSemanticFacts appender, Func<SemanticRebuiltWorld> rebuilt, SemanticBodyExecution? bodies = null) : this(plan, appender, bodies: bodies)
    {
        _worldProvider = rebuilt;
    }

    /// <inheritdoc/>
    public SemanticExecutionPlan Plan { get; }

    /// <inheritdoc/>
    public string? FaultReason { get; private set; }

    internal SemanticAppendDeadline AppendDeadline { get; init; } = SemanticAppendDeadline.SystemClock;

    internal ISemanticFactReader? FactReader { get; init; }

    internal SemanticCalendarZones Zones { get; init; } = SemanticCalendarZones.Empty;

    internal TimeProvider QueryTime { get; init; } = TimeProvider.System;

    /// <inheritdoc/>
    public void Dispose()
    {
        StopComparing();
        _bodies?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _gate.Dispose();
    }

    /// <inheritdoc/>
    public async Task<SemanticExecutionResult> Execute(
        SemanticCommand command,
        IReadOnlyDictionary<string, JsonElement> payload,
        ClaimsPrincipal principal,
        SemanticCommandOccurrence occurrence,
        bool validateOnly)
    {
        await _gate.WaitAsync();
        try
        {
            InitializeWorld();
            if (FaultReason is not null)
            {
                return Faulted();
            }

            if (UnsupportedImplementation(command) is { } unsupported)
            {
                return unsupported;
            }

            if (!await CompareBeforeDeciding())
            {
                return Faulted();
            }

            var decision = Prepare(command, payload, principal, occurrence);

            return validateOnly ? decision(_world) : await Commit(decision, occurrence);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public async Task Receive(SemanticFact fact, SemanticCommandOccurrence occurrence, SemanticInboxDelivery? delivery = null)
    {
        await _gate.WaitAsync();
        try
        {
            InitializeWorld();
            if (FaultReason is not null)
            {
                throw new InvalidOperationException(FaultReason);
            }

            if (delivery is not null && _appender is IAppendSemanticSettlements settling && await settling.Replay(delivery, occurrence))
            {
                return;
            }

            var result = await CompareBeforeDeciding()
                ? await Commit(world => _evaluator.ExtendWorld(Plan, world, [fact]), occurrence, delivery)
                : Faulted();
            if (result is not SemanticAccepted)
            {
                throw new InvalidOperationException($"A foreign event could not be settled: {result}");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public Task<SemanticExecutionResult> Query(SemanticKeyedQuery query, SemanticValue key, ClaimsPrincipal principal) => Query(query, key, principal, []);

    /// <inheritdoc/>
    public async Task<SemanticExecutionResult> Query(SemanticKeyedQuery query, SemanticValue key, ClaimsPrincipal principal, ImmutableArray<SemanticQueryFilterValue> filters)
    {
        await _gate.WaitAsync();
        try
        {
            InitializeWorld();
            if (FaultReason is not null)
            {
                return Faulted();
            }

            if (_appender is ISemanticFactTail tail && !await Refresh(tail))
            {
                return Faulted();
            }

            if (UnsupportedImplementation(query: query) is { } unsupported)
            {
                return unsupported;
            }

            var request = Zones.Apply(SemanticExecutionRequest.ForQueries([new(query.Id, key) { Filters = filters }]) with
            {
                Occurrence = SemanticQueryCalendarSupport.UsesClock(query) ? new(QueryTime.GetUtcNow(), string.Empty, string.Empty, string.Empty) { IsTimeOnly = true } : null,
                Caller = SemanticCallers.From(principal)
            });
            return _evaluator.Execute(Plan, _world, request);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<ImmutableArray<SemanticReadModelInstance>> ReadModels(SemanticId model)
    {
        await _gate.WaitAsync();
        try
        {
            InitializeWorld();
            if (FaultReason is not null)
            {
                return [];
            }

            if (_appender is ISemanticFactTail tail && !await Refresh(tail))
            {
                ThrowIfUnread();
                return [];
            }

            return [.. _world.ReadModels.Where(instance => instance.ReadModel == model)];
        }
        finally
        {
            _gate.Release();
        }
    }

    internal (TimeProvider Clock, TimeZoneInfo Zone)? LiveQueryCalendar(SemanticKeyedQuery query)
    {
        if (!SemanticQueryCalendarSupport.UsesClock(query))
        {
            return null;
        }

        var suppliedZone = SemanticQueryCalendarSupport.ContextMember(query) switch
        {
            null => null,
            SemanticCommandClockSupport.BuiltInContextMember => Zones.ContextTimeZone,
            var member => Zones.ContextTimeZones.GetValueOrDefault(member)
        };

        // As in Query, only a query's context calendar takes a host-supplied zone; the evaluator already validated it.
        var (zoneId, _) = SemanticQueryCalendarSupport.ScenarioZone(Plan.Model.Application, query, suppliedZone);
        return zoneId is not null && TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone) ? (QueryTime, zone) : null;
    }

    static SemanticRejected ClockOffsetRejection(SemanticWorld world) =>
        new(world, SemanticRejectionCategory.Contract, null, SemanticCommandClockSupport.OffsetOutsideRange);

    static bool ClockOffsetOverflows(SemanticApplication application, SemanticCommand command, SemanticExecutionRequest request)
    {
        if (request.Occurrence is not { } occurrence) return false;
        var suppliedZone = SemanticCommandClockSupport.ContextMember(command) switch
        {
            null => null,
            SemanticCommandClockSupport.BuiltInContextMember => request.ContextTimeZone,
            var member => request.ContextTimeZones.GetValueOrDefault(member)
        };
        var (zone, _) = SemanticCommandClockSupport.RuntimeZone(application, command, suppliedZone);
        return SemanticCommandClockSupport.OffsetOverflows(command, occurrence.Occurred, zone);
    }

    SemanticUnsupported Faulted() => new(_world, SemanticExecutionCapability.Unknown, (FaultReason ?? _readFailure)!);

    // An empty answer would read as an empty world, so a read that failed without faulting the session must be refused.
    void ThrowIfUnread()
    {
        if (FaultReason is null && _readFailure is { } reason)
        {
            throw new SemanticQueryUnsupported(reason);
        }
    }

    SemanticUnsupported? UnsupportedImplementation(SemanticCommand? command = null, SemanticKeyedQuery? query = null)
    {
        // Match Host model admission even for runtimes created directly, before evaluating or settling any command.
        if (Plan.Commands.Values.SelectMany(SemanticVersionFeatures.UnsupportedReadRequirements).FirstOrDefault() is { } feature)
        {
            return new(_world, SemanticExecutionCapability.Command, $"{feature.Code}: {feature.Message}");
        }

        // Without the prefix the runtime would decide from, and write to, the wrong stream.
        if (Plan.Model.Application.EventSources.SelectMany(source => source.Streams).FirstOrDefault(stream => stream.StreamIdPrefix is not null) is { } prefixed)
        {
            return new(_world, SemanticExecutionCapability.Unknown, $"STAGE-ESM-016: Stream '{prefixed.Name}' declares a stream id prefix, which Stage does not support yet (Cratis/Stage#1564).");
        }

        if (command is not null && SemanticRunAdmission.CommandRangeRefusal(Plan, command) is { } clockRefusal)
        {
            return new(_world, SemanticExecutionCapability.Command, clockRefusal.Details);
        }

        if (command is not null && SemanticRunAdmission.CommandValidationRefusal(Plan, command) is { } validationRefusal)
        {
            return new(_world, SemanticExecutionCapability.Command, validationRefusal);
        }

        var refusal = ArtifactRefusal(command, query);
        if (refusal is null) return null;
        var capability = Enum.TryParse<SemanticExecutionCapability>(refusal.Capability.ToString(), out var parsed) ? parsed : SemanticExecutionCapability.Unknown;

        return new(_world, capability, refusal.Details);
    }

    SemanticUnsupportedCapability? ArtifactRefusal(SemanticCommand? command, SemanticKeyedQuery? query)
    {
        var artifact = command?.Id ?? query?.Id;
        var refusal = artifact is { } id ? SemanticPlanAdmission.Check(Plan, id) : null;
        refusal ??= command is null ? null : SemanticImplementationReach.ForCommand(Plan, command, _bodies);

        return refusal ?? (query is null ? null : SemanticImplementationReach.ForQuery(Plan, query, _bodies));
    }

    void InitializeWorld()
    {
        if (_worldProvider is not { } provider)
        {
            return;
        }

        var rebuilt = provider();
        _world = rebuilt.World;
        _knownTail = rebuilt.Tail;
        _worldProvider = null;
    }

    SemanticExecutionResult Settle(SemanticAccepted accepted, SemanticCommandOccurrence occurrence, out bool invokedCommands)
    {
        var evaluator = new ReactionEvaluator(this, _evaluator, occurrence);
        var settlement = new SemanticReactionSettlement(evaluator);
        var result = settlement.Settle(Plan, accepted.World, accepted.Facts, occurrence.Occurred);
        invokedCommands = evaluator.InvokedCommands;

        return result is SemanticAccepted settled
            ? accepted with { World = settled.World, Facts = accepted.Facts.AddRange(settled.Facts) }
            : result with { World = _world };
    }

    Func<SemanticWorld, SemanticExecutionResult> Prepare(SemanticCommand command, IReadOnlyDictionary<string, JsonElement> payload, ClaimsPrincipal principal, SemanticCommandOccurrence occurrence)
    {
        var unknown = payload.Keys.FirstOrDefault(key => command.Properties.Where(property => !property.IsGenerated).All(property => !string.Equals(property.Name, key, StringComparison.OrdinalIgnoreCase)));
        var request = Zones.Apply(SemanticExecutionRequest.Create(command.Id, [], []) with
        {
            Caller = SemanticCallers.From(principal),
            Occurrence = occurrence
        });
        SemanticExecutionRequest WithValues(ImmutableArray<SemanticPropertyValue> values) => request with
        {
            Values = values,
            GeneratedValues = SemanticGeneratedValues.For(command, Plan.Model, occurrence.Occurred)
        };
        try
        {
            var values = SemanticJsonValues.Bind(command.Properties.Where(property => !property.IsGenerated), payload, Plan.Model);
            if (unknown is not null && _bodies?.Runs(command) == true)
            {
                return RefuseBeforeHandler(WithValues(values), $"Unknown command property '{unknown}'.");
            }

            var decision = _evaluator.Decide(Plan, _world, WithValues(values));

            return world => SettleCommand(decision, (command, request), unknown, world);
        }
        catch (ArgumentOutOfRangeException) when (ClockOffsetOverflows(Plan.Model.Application, command, request))
        {
            // The reference evaluator applies clock offsets after authorization, only on evaluated branches.
            return ClockOffsetRejection;
        }
        catch (UnsupportedSemanticValue exception)
        {
            // Authorization is the evaluator's first decision, even for payloads the JSON binder cannot represent.
            var emptyValues = command.Properties.Where(property => !property.IsGenerated).Select(property => new SemanticPropertyValue(property.Id, SemanticValue.Null)).ToImmutableArray();
            if (_bodies?.Runs(command) == true)
            {
                return RefuseBeforeHandler(WithValues(emptyValues), exception.Message);
            }

            var authorization = _evaluator.Execute(Plan, _world, WithValues(emptyValues));
            return world => authorization is SemanticRejected { Category: SemanticRejectionCategory.Unauthorized } or SemanticUnsupported
                ? authorization with { World = world }
                : new SemanticRejected(world, SemanticRejectionCategory.Contract, null, exception.Message);
        }
    }

    // The payload is already refused, so only authorization is decided: an evaluator without bodies never runs the handler.
    Func<SemanticWorld, SemanticExecutionResult> RefuseBeforeHandler(SemanticExecutionRequest request, string details)
    {
        var authorization = new SemanticEvaluator().Execute(Plan, _world, request);
        return world => authorization is SemanticRejected { Category: SemanticRejectionCategory.Unauthorized }
            ? authorization with { World = world }
            : new SemanticRejected(world, SemanticRejectionCategory.Contract, null, details);
    }

    SemanticExecutionResult SettleCommand(SemanticDecision decision, (SemanticCommand Command, SemanticExecutionRequest Request) invocation, string? unknown, SemanticWorld world)
    {
        SemanticExecutionResult result;
        try
        {
            result = decision.Commit(world);
        }
        catch (ArgumentOutOfRangeException) when (ClockOffsetOverflows(Plan.Model.Application, invocation.Command, invocation.Request))
        {
            return ClockOffsetRejection(world);
        }

        if (unknown is not null && result is not SemanticRejected { Category: SemanticRejectionCategory.Unauthorized })
        {
            return new SemanticRejected(world, SemanticRejectionCategory.Contract, null, $"Unknown command property '{unknown}'.");
        }

        return SemanticGeneratedValues.ReportDefect(invocation.Command, Plan.Model.Application, result);
    }

    sealed class ReactionEvaluator(SemanticRuntime runtime, ISemanticEvaluator evaluator, SemanticCommandOccurrence occurrence) : ISemanticEvaluator
    {
        internal bool InvokedCommands { get; private set; }

        public SemanticExecutionResult Execute(SemanticExecutionPlan plan, SemanticWorld world, SemanticExecutionRequest request)
        {
            InvokedCommands = true;
            var command = plan.Commands.GetValueOrDefault(request.Command);
            if (runtime.UnsupportedImplementation(command) is { } unsupported)
            {
                return unsupported with { World = world };
            }

            if (command is not null && request.GeneratedValues.IsDefaultOrEmpty)
            {
                request = request with { GeneratedValues = SemanticGeneratedValues.For(command, plan.Model, request.Occurrence?.Occurred ?? occurrence.Occurred) };
            }

            request = runtime.Zones.Apply(request);
            try
            {
                return SemanticGeneratedValues.ReportDefect(command, plan.Model.Application, evaluator.Execute(plan, world, request));
            }
            catch (ArgumentOutOfRangeException) when (command is not null && ClockOffsetOverflows(plan.Model.Application, command, request))
            {
                return ClockOffsetRejection(world);
            }
        }
    }
}
