// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Host;

// Holds the event sources that already have the event of one unique event constraint, while the facts of a history pass in append order.
internal sealed class SemanticRebuildOccurrences(SemanticConstraint constraint)
{
    readonly HashSet<SemanticValue> _occurred = [with(comparer: new ConstrainedValueComparer(false))];

    // The fact must be of an event the constraint targets.
    internal bool Violates(SemanticFact fact) => !_occurred.Add(fact.Destination);

    // Called for every fact, after its own occurrence is checked: a releasing event need not be a target, and can be one.
    internal void Release(SemanticFact fact)
    {
        if (constraint.ReleasedBy.Contains(fact.EventContract))
        {
            _occurred.Remove(fact.Destination);
        }
    }
}
