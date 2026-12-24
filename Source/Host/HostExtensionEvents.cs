// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using Cratis.Chronicle.Events;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Host.Published;
using Cratis.Stage.Semantics;
using StoredEventType = Cratis.Chronicle.Contracts.Sequences.EventType;

namespace Cratis.Stage.Host;

/// <summary>
/// Knows the events the host's own extensions append to the event log next to the events of the model.
/// </summary>
/// <remarks>
/// They are not facts of the model, so reading the log skips them by exact id without decoding them. It does so whether or not the
/// extension is enabled now, because events it appended earlier stay in the log. Any other unknown event is still refused.
/// </remarks>
internal static class HostExtensionEvents
{
    static readonly FrozenSet<string> _ids = NotesChronicleArtifacts.CreateProvider().EventTypes
        .Select(type => type.GetEventType().Id.Value)
        .ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Gets the ids of the event types the extensions append.
    /// </summary>
    internal static IReadOnlySet<string> Ids => _ids;

    /// <summary>
    /// Gets whether a stored event is a fact of the model, or at least claims to be: neither a dispatch intent nor an event of an extension.
    /// </summary>
    /// <param name="plan">The execution plan.</param>
    /// <param name="type">The type of the stored event.</param>
    /// <returns><see langword="true"/> when the event must be read as a fact.</returns>
    internal static bool IsFact(SemanticExecutionPlan plan, StoredEventType type) =>
        !SemanticDispatchIntents.IsDispatchIntent(type) && (!_ids.Contains(type.Id) || IsModeled(plan, type.Id));

    /// <summary>
    /// Refuses a model that stores an event under a name an enabled extension uses, since the two could not be told apart in the log.
    /// </summary>
    /// <param name="plan">The execution plan.</param>
    /// <exception cref="PublishedModeRefused">The model stores an event under a name the extensions use.</exception>
    internal static void EnsureDistinct(SemanticExecutionPlan plan)
    {
        var shared = plan.Events.Values.Select(SemanticStoredEventNames.Of).Where(_ids.Contains).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (shared.Length > 0)
        {
            throw new PublishedModeRefused([.. shared.Select(name => $"Notes is enabled but the model stores an event under the name '{name}', which Notes uses.")]);
        }
    }

    static bool IsModeled(SemanticExecutionPlan plan, string id) => plan.Events.Values.Any(contract => SemanticStoredEventNames.Of(contract) == id);
}
