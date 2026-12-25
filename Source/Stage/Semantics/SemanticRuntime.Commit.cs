// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Runtime;

namespace Cratis.Stage.Semantics;

internal sealed partial class SemanticRuntime
{
    // Also used by the corpus specs to replay one prepared decision against several durable worlds.
    internal async Task<SemanticExecutionResult> Commit(Func<SemanticWorld, SemanticExecutionResult> decision, SemanticCommandOccurrence occurrence, SemanticInboxDelivery? delivery = null)
    {
        var decidedWorld = _world;
        var initial = decision(decidedWorld);

        if (_appender is not ISemanticFactTail tail)
        {
            // Refusals need no write; without a tail capability, keep the world they were decided against.
            if (initial is SemanticRejected { Category: SemanticRejectionCategory.Unauthorized or SemanticRejectionCategory.Validation })
            {
                return initial;
            }

            Fault("The fact appender cannot verify Chronicle's event-log tail.");
            return Faulted();
        }

        for (var attempt = 0; attempt < 8; attempt++)
        {
            // Extends only: a decision cannot commit to a world whose earlier facts changed after it was made.
            if (!await Extend(tail))
            {
                return Faulted();
            }

            var evaluated = ReferenceEquals(_world, decidedWorld) ? initial : decision(_world);
            if (evaluated is not SemanticAccepted accepted)
            {
                return evaluated;
            }

            var result = Settle(accepted, occurrence, out var invokedCommands);
            if (result is not SemanticAccepted settled)
            {
                return result;
            }

            var before = _knownTail;
            try
            {
                if (!await AppendSettlement(settled, occurrence, tail, delivery))
                {
                    // A receipt confirms the redelivery without applying its re-evaluated facts.
                    return FaultReason is null ? settled : Faulted();
                }
            }
            catch (SemanticFactTailChanged)
            {
                // This marker guarantees nothing was written. Never re-decide invoked commands (0017).
                if (invokedCommands || FactReader is null)
                {
                    return TailConflict();
                }

                continue;
            }
            catch (SemanticSettlementNotDispatched notDispatched)
            {
                // Nothing reached the event log, so the session stays usable. Never re-decide invoked commands (0017).
                return new SemanticUnsupported(_world, SemanticExecutionCapability.Unknown, $"The settlement could not be staged and nothing was appended: {notDispatched.InnerException?.Message}");
            }
            catch (Exception exception)
            {
                return await AppendFailure(tail, before, exception);
            }

            _world = settled.World;
            _knownTail = before;

            // Only what reached the event log moves its tail; a published event went to the outbox.
            var logged = SemanticPublicEvents.Logged(Plan, settled.Facts);
            if (logged > 0)
            {
                _knownTail = before == ulong.MaxValue ? (ulong)logged - 1 : before + (ulong)logged;
            }

            PublishChange();

            return settled;
        }

        return TailConflict();
    }

    async Task<bool> AppendSettlement(SemanticAccepted settled, SemanticCommandOccurrence occurrence, ISemanticFactTail tail, SemanticInboxDelivery? delivery)
    {
        var before = _knownTail;

        // The settlement appender bounds each RPC. Do not abandon a multi-RPC settlement while it is still staging.
        if (_appender is IAppendSemanticSettlements settling)
        {
            if (delivery is not null)
            {
                return await settling.Append(settled.Facts, occurrence, before, delivery);
            }

            await settling.Append(settled.Facts, occurrence, before);
        }
        else if (_appender is IAppendSemanticFactsAtTail guarded)
        {
            // Empty successes validate the same durable pre-batch boundary as nonempty batches.
            await AppendDeadline.WaitFor(guarded.Append(settled.Facts, occurrence, before));
        }
        else if (SemanticPublicEvents.Logged(Plan, settled.Facts) > 0)
        {
            // Legacy appenders retain their preflight check but cannot close the append race.
            await AppendDeadline.WaitFor(_appender.Append(settled.Facts, occurrence));
        }
        else if (await AppendDeadline.WaitFor(tail.Tail()) != before)
        {
            Fault("The event-log tail changed outside this session; the legacy appender cannot guard an empty batch.");
            return false;
        }

        return true;
    }

    // A fault changes every answer the world gives, so live subscriptions must hear it and fail closed.
    void Fault(string reason)
    {
        FaultReason = reason;
        PublishChange();
    }

    SemanticConflict TailConflict() => new(_world, SemanticConflictCategory.DecisionStateChanged, "The event-log tail changed before the settled batch could be persisted.");

    // Returns false when the operation cannot continue. A diverged log faults the session; a read that merely failed
    // changed nothing, so it refuses this operation only and the next one reads again.
    async Task<bool> Refresh(ISemanticFactTail tail) => await Extend(tail) && await Compare();

    async Task<bool> Extend(ISemanticFactTail tail)
    {
        _readFailure = null;
        ulong through;
        try
        {
            through = await AppendDeadline.WaitFor(tail.Tail());
        }
        catch (Exception exception)
        {
            _readFailure = $"Cannot read the event-log tail: {exception.Message}";
            return false;
        }

        try
        {
            if (through == _knownTail)
            {
                return true;
            }

            if (FactReader is null || through == ulong.MaxValue || (_knownTail != ulong.MaxValue && through < _knownTail))
            {
                Fault($"The event-log tail changed outside this session ({_knownTail} -> {through}) and cannot be extended safely.");
                return false;
            }

            var from = _knownTail == ulong.MaxValue ? 0 : _knownTail + 1;
            var suffix = await AppendDeadline.WaitFor(FactReader.Read(from, through));
            if (suffix.Records != through - from + 1)
            {
                Fault("The outside event-log suffix could not be read completely.");
                return false;
            }

            if (suffix.Facts.IsEmpty)
            {
                // Records that are not facts moved the log tail without changing the world.
                _knownTail = through;
                return true;
            }

            var extended = _evaluator.ExtendWorld(SemanticProjectionAdmission.ForReplay(Plan), _world, suffix.Facts);
            if (extended is not SemanticAccepted accepted)
            {
                Fault($"The outside event-log suffix cannot extend the semantic world: {extended}");
                return false;
            }

            _world = accepted.World;
            _knownTail = through;
            PublishChange();

            return true;
        }
        catch (Exception exception) when (exception is SemanticFactReadFailed or TimeoutException)
        {
            _readFailure = $"Cannot read the outside facts: {exception.Message}";
            return false;
        }
        catch (Exception exception)
        {
            Fault($"Cannot read the outside facts: {exception.Message}");
            return false;
        }
    }

    async Task<SemanticExecutionResult> AppendFailure(ISemanticFactTail tail, ulong before, Exception exception)
    {
        try
        {
            var after = await AppendDeadline.WaitFor(tail.Tail());
            if (after == before && exception is ProducedEventConstraintRejected)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception).Throw();
            }

            // Chronicle answered with a refusal and its stored log has not moved, so the session stays usable.
            if (after == before && exception is SemanticAppendRefused)
            {
                return new SemanticUnsupported(_world, SemanticExecutionCapability.Unknown, "The event store refused the append and nothing was appended.");
            }

            Fault($"Append outcome is unknown (tail {before} -> {after}): {exception.Message}");
        }
        catch (Exception tailFailure) when (!ReferenceEquals(tailFailure, exception))
        {
            Fault($"Append outcome is unknown; the event-log tail cannot be read: {tailFailure.Message}");
        }

        return Faulted();
    }
}
