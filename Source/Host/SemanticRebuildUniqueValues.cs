// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Host;

// Holds the active claims of one unique value constraint while the facts of a history pass in append order.
// Only the latest claim or release of an event source counts. An accepted history never has the same values under two owners.
internal sealed class SemanticRebuildUniqueValues(SemanticExecutionPlan plan, SemanticConstraint constraint)
{
    readonly Dictionary<ImmutableArray<SemanticValue>, SemanticValue> _ownerByValues = [with(comparer: new ConstrainedValueComparer(constraint.IgnoreCasing))];
    readonly Dictionary<SemanticValue, ImmutableArray<SemanticValue>> _valuesByOwner = [with(comparer: new ConstrainedValueComparer(false))];

    // The fact must be of an event the constraint targets. Its claim replaces the earlier one of its event source, also when it claims nothing.
    internal bool Violates(SemanticFact fact)
    {
        Remove(fact.Destination);
        var values = Constrained(fact);
        if (values.IsEmpty)
        {
            return false;
        }

        if (!_ownerByValues.TryAdd(values, fact.Destination))
        {
            return true;
        }

        _valuesByOwner[fact.Destination] = values;

        return false;
    }

    // Called for every fact, after its own claim is checked: a releasing event need not be a target, and can be one.
    internal void Release(SemanticFact fact)
    {
        if (constraint.ReleasedBy.Contains(fact.EventContract))
        {
            Remove(fact.Destination);
        }
    }

    void Remove(SemanticValue owner)
    {
        if (_valuesByOwner.Remove(owner, out var values))
        {
            _ownerByValues.Remove(values);
        }
    }

    ImmutableArray<SemanticValue> Constrained(SemanticFact fact)
    {
        var target = constraint.Targets.First(candidate => candidate.EventContract == fact.EventContract);
        var constrained = target.Properties
            .Select(property => (Property: property, fact.Values.FirstOrDefault(value => value.TargetProperty == property)?.Value))
            .ToArray();

        // Chronicle can return a personal value as empty. That is no value to compare, so the event claims nothing,
        // also when a composite constraint has other values: the full combination is no longer known.
        var properties = plan.Events[fact.EventContract].Properties;
        return constrained.Any(value => SemanticWorldRebuilder.IsEmptyPersonal(properties.Single(property => property.Id == value.Property).Type, value.Value, plan.Model.Application))
            ? []
            : [.. constrained.Select(value => value.Value).Where(value => value is not null and not SemanticNullValue).Select(value => value!)];
    }
}
