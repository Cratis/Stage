// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Host;

// Holds the active claims of one no overlap constraint while the facts of a history pass in append order. Only the latest claim
// or release of an event source counts, and a claim is only compared with the claims of its own scope.
internal sealed class SemanticRebuildIntervalClaims(SemanticExecutionPlan plan, SemanticConstraint constraint)
{
    readonly Dictionary<SemanticId, SemanticRebuildIntervals> _targets = [];
    readonly Dictionary<ImmutableArray<SemanticValue>, Dictionary<SemanticValue, SemanticRebuildIntervals.Interval>> _scopes = [with(new ScopeComparer())];
    readonly Dictionary<SemanticValue, Dictionary<SemanticValue, SemanticRebuildIntervals.Interval>> _scopeByOwner = [];

    // The fact must be of an event the constraint targets. Its claim replaces the earlier one of its event source, also when it claims no period.
    internal bool Violates(SemanticFact fact)
    {
        Remove(fact.Destination);
        if (TargetOf(fact.EventContract).Read(fact) is not { } claim)
        {
            return false;
        }

        if (!_scopes.TryGetValue(claim.Scope, out var claims))
        {
            _scopes[claim.Scope] = claims = [];
        }

        if (claims.Values.Any(claim.Interval.Conflicts))
        {
            return true;
        }

        claims[fact.Destination] = claim.Interval;
        _scopeByOwner[fact.Destination] = claims;

        return false;
    }

    // Called for every fact, after its own claim is checked: a releasing event need not be a target.
    internal void Release(SemanticFact fact)
    {
        if (constraint.ReleasedBy.Contains(fact.EventContract))
        {
            Remove(fact.Destination);
        }
    }

    void Remove(SemanticValue owner)
    {
        if (_scopeByOwner.Remove(owner, out var claims))
        {
            claims.Remove(owner);
        }
    }

    SemanticRebuildIntervals TargetOf(SemanticId eventContract)
    {
        if (!_targets.TryGetValue(eventContract, out var target))
        {
            _targets[eventContract] = target = new(plan, constraint, constraint.Targets.First(candidate => candidate.EventContract == eventContract));
        }

        return target;
    }

    sealed class ScopeComparer : IEqualityComparer<ImmutableArray<SemanticValue>>
    {
        public bool Equals(ImmutableArray<SemanticValue> x, ImmutableArray<SemanticValue> y) => x.SequenceEqual(y);

        public int GetHashCode(ImmutableArray<SemanticValue> obj)
        {
            var hash = default(HashCode);
            foreach (var value in obj)
            {
                hash.Add(value);
            }

            return hash.ToHashCode();
        }
    }
}
