// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Host;

// Mirrors the reference's append-order constraint check. The reference enforcement is internal;
// refuse unknown shapes rather than treating a historical claim as valid by default.
internal static class SemanticRebuildConstraints
{
    internal static void Check(SemanticExecutionPlan plan, ImmutableArray<SemanticFact> facts)
    {
        var uniqueValues = plan.Constraints.Values.Where(value => value.Kind == SemanticConstraintKind.UniquePropertyValue)
            .ToDictionary(value => value.Name, value => new SemanticRebuildUniqueValues(plan, value));
        var occurrences = plan.Constraints.Values.Where(value => value.Kind == SemanticConstraintKind.UniqueEventOccurrence)
            .ToDictionary(value => value.Name, value => new SemanticRebuildOccurrences(value));
        var intervals = plan.Constraints.Values.Where(value => value.Kind == SemanticConstraintKind.NonOverlappingInterval)
            .ToDictionary(value => value.Name, value => new SemanticRebuildIntervalClaims(plan, value));
        foreach (var fact in facts)
        {
            foreach (var constraint in plan.Constraints.Values.Where(value => Target(value, fact.EventContract) is not null)
                .OrderBy(value => value.Name, StringComparer.Ordinal))
            {
                if (constraint.Kind switch
                {
                    SemanticConstraintKind.UniquePropertyValue => uniqueValues[constraint.Name].Violates(fact),
                    SemanticConstraintKind.UniqueEventOccurrence => occurrences[constraint.Name].Violates(fact),
                    SemanticConstraintKind.NonOverlappingInterval => intervals[constraint.Name].Violates(fact),
                    _ => throw new SemanticWorldRebuildRefused($"Constraint '{constraint.Name}' cannot be verified on rebuild.")
                })
                {
                    throw new SemanticWorldRebuildRefused($"Historical facts violate constraint '{constraint.Name}'.");
                }
            }

            foreach (var claims in uniqueValues.Values)
            {
                claims.Release(fact);
            }

            foreach (var occurred in occurrences.Values)
            {
                occurred.Release(fact);
            }

            foreach (var claims in intervals.Values)
            {
                claims.Release(fact);
            }
        }
    }

    static SemanticConstraintTarget? Target(SemanticConstraint constraint, SemanticId id) => constraint.Targets.FirstOrDefault(target => target.EventContract == id);
}
