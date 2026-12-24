// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Knows which properties of the events in the event log can hold personal data.
/// </summary>
/// <remarks>
/// An event this application publishes or receives is left out: it is stored in an outbox or an inbox, not in the event log.
/// </remarks>
internal sealed class SemanticPersonalData
{
    readonly SemanticExecutionPlan _plan;
    readonly Dictionary<SemanticId, HashSet<SemanticId>> _properties;

    /// <summary>
    /// Initializes a new instance of the <see cref="SemanticPersonalData"/> class.
    /// </summary>
    /// <param name="plan">The plan declaring the events.</param>
    internal SemanticPersonalData(SemanticExecutionPlan plan)
    {
        _plan = plan;
        _properties = plan.Events.Values
            .Where(contract => !SemanticPublicEvents.IsPublished(contract) && !SemanticPublicEvents.IsForeign(contract))
            .Select(contract => (contract.Id, Properties: contract.Properties
                .Where(property => IsPersonal(property.Type, plan.Model.Application, []))
                .Select(property => property.Id)
                .ToHashSet()))
            .Where(entry => entry.Properties.Count > 0)
            .ToDictionary(entry => entry.Id, entry => entry.Properties);
    }

    /// <summary>
    /// Gets whether no event in the event log can hold personal data.
    /// </summary>
    internal bool IsEmpty => _properties.Count == 0;

    /// <summary>
    /// Gets the contracts of the events that can hold personal data.
    /// </summary>
    internal IReadOnlyCollection<SemanticId> Events => _properties.Keys;

    /// <summary>
    /// Gets whether a fact can hold personal data.
    /// </summary>
    /// <param name="fact">The fact.</param>
    /// <returns><see langword="true"/> when its event has a property that can.</returns>
    internal bool IsIn(SemanticFact fact) => _properties.ContainsKey(fact.EventContract);

    /// <summary>
    /// Gets whether two facts stand for the same stored event: the same event type on the same event source.
    /// </summary>
    /// <param name="held">The fact the world holds.</param>
    /// <param name="stored">The fact the event log returned.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    internal static bool AreSameEvent(SemanticFact held, SemanticFact stored) =>
        held.EventContract == stored.EventContract && EventSource(held) == EventSource(stored);

    /// <summary>
    /// Gets whether the personal properties of two facts of one event hold the same values.
    /// </summary>
    /// <param name="held">The fact the world holds.</param>
    /// <param name="stored">The fact the event log returned.</param>
    /// <returns><see langword="true"/> when they do; a missing value equals null.</returns>
    internal bool Same(SemanticFact held, SemanticFact stored) => Text(held) == Text(stored);

    /// <summary>
    /// Takes the personal properties of a stored fact into the fact the world holds, and keeps everything else.
    /// </summary>
    /// <param name="held">The fact the world holds.</param>
    /// <param name="stored">The fact the event log returned.</param>
    /// <returns>The held fact with the stored personal properties.</returns>
    internal SemanticFact Take(SemanticFact held, SemanticFact stored)
    {
        var personal = _properties[held.EventContract];
        return held with
        {
            Values =
            [
                .. _plan.Events[held.EventContract].Properties
                    .Select(property => ValueOf(personal.Contains(property.Id) ? stored : held, property.Id))
                    .OfType<SemanticPropertyValue>()
            ]
        };
    }

    static bool IsPersonal(SemanticTypeReference type, SemanticApplication application, HashSet<SemanticId> visited) => type.Kind switch
    {
        SemanticTypeReferenceKind.Concept => application.Concepts.Single(concept => concept.Id == type.Target).Compliance?.Personal is not null,

        // A type met again inside itself adds nothing that its first visit does not find.
        SemanticTypeReferenceKind.CompositeType => visited.Add(type.Target) &&
            application.Types.Single(candidate => candidate.Id == type.Target).Properties.Any(property => IsPersonal(property.Type, application, visited)),
        _ => false
    };

    static SemanticPropertyValue? ValueOf(SemanticFact fact, SemanticId property) => fact.Values.FirstOrDefault(value => value.TargetProperty == property);

    static string EventSource(SemanticFact fact) => SemanticJsonValues.ToObject(fact.Destination)?.ToString() ?? string.Empty;

    string Text(SemanticFact fact)
    {
        var personal = _properties[fact.EventContract];
        return JsonSerializer.Serialize(_plan.Events[fact.EventContract].Properties
            .Where(property => personal.Contains(property.Id))
            .Select(property => ValueOf(fact, property.Id) is { } held ? SemanticJsonValues.ToObject(held.Value, property.Type, _plan.Model.Application) : null));
    }
}
