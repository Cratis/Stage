// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Realization;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Matches a consumer's foreign events to the declared contracts of their origin event stores.
/// </summary>
internal static class SemanticOriginContracts
{
    /// <summary>
    /// Matches imports by event identity and reports incompatible contracts.
    /// </summary>
    /// <param name="context">The indexed consumer application.</param>
    /// <param name="references">The admitted import inputs.</param>
    /// <param name="diagnostics">The blocking diagnostics to add to.</param>
    /// <returns>The contracts matched to their consumer declarations.</returns>
    internal static IReadOnlyDictionary<SemanticId, OriginContractEvent> Match(
        SemanticApplicationContext context,
        ImmutableArray<OriginContractsReference> references,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        var localEvents = context.Events.Values.ToLookup(SemanticOriginContractsExport.EventId, StringComparer.Ordinal);
        var foreignEvents = context.Events.Values.Where(@event => @event.Origin is not null).ToLookup(@event => @event.Origin, StringComparer.Ordinal);
        var clrNames = context.GeneratedTypes.Select(type => $"{type.Namespace}.{type.Name}").ToHashSet(StringComparer.Ordinal);
        var importedIds = new HashSet<string>(StringComparer.Ordinal);
        var matches = new Dictionary<SemanticId, OriginContractEvent>();
        foreach (var reference in references)
        {
            var origin = reference.Manifest;
            var consumers = foreignEvents[origin.EventStore];
            if (!consumers.Any())
            {
                diagnostics.Add(Error(context.Application.Id, "An origin contracts import is not used by any foreign event. Remove the unused import."));
            }

            var contracts = origin.Events.ToDictionary(@event => (@event.Id, @event.Generation));
            foreach (var consumer in consumers)
            {
                var key = (Id: SemanticOriginContractsExport.EventId(consumer), Generation: consumer.Revision.Value);
                if (!contracts.TryGetValue(key, out var contract))
                {
                    diagnostics.Add(Mismatch(consumer, $"event type id '{key.Id}' at generation {key.Generation} is missing"));
                    continue;
                }

                ValidateProperties(context, consumer, contract, diagnostics);
                matches.Add(consumer.Id, contract);
            }

            ValidateCollisions(context, origin, localEvents, clrNames, importedIds, diagnostics);
        }
        return matches;
    }

    /// <summary>Refuses rendering with an incompatible or unsupported origin import.</summary>
    /// <param name="owner">The affected event or application.</param>
    /// <param name="message">The reason and corrective action.</param>
    /// <returns>The blocking renderer diagnostic.</returns>
    internal static ArtifactRenderDiagnostic Error(SemanticId owner, string message) =>
        new("STAGE-IMPORT-001", ArtifactRenderDiagnosticSeverity.Error, message, owner);

    static bool IsSupported(string kind) =>
        string.Equals(kind, "primitive", StringComparison.Ordinal) || string.Equals(kind, "concept", StringComparison.Ordinal);

    static void ValidateProperties(SemanticApplicationContext context, SemanticEventContract consumer, OriginContractEvent contract, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var properties = contract.Properties.ToDictionary(property => property.Name, StringComparer.Ordinal);
        foreach (var unsupported in contract.Properties.Where(property => !IsSupported(property.Kind)))
        {
            diagnostics.Add(Mismatch(consumer, $"property '{unsupported.Name}' is a {unsupported.Kind} at the origin, which is not supported for imported events"));
        }

        foreach (var property in consumer.Properties)
        {
            var local = SemanticOriginContractsExport.Property(property, context);
            if (!IsSupported(local.Kind))
            {
                diagnostics.Add(Mismatch(consumer, $"property '{local.Name}' is a {local.Kind}, which is not supported for imported events"));
            }
            else if (!properties.TryGetValue(local.Name, out var origin))
            {
                diagnostics.Add(Mismatch(consumer, $"property '{local.Name}' is missing at the origin"));
            }
            else if (IsSupported(origin.Kind) && local.Primitive != origin.Primitive)
            {
                diagnostics.Add(Mismatch(consumer, $"property '{local.Name}' is {local.Primitive} here and {origin.Primitive} at the origin"));
            }
            else if (IsSupported(origin.Kind) && !local.Optional && origin.Optional)
            {
                diagnostics.Add(Mismatch(consumer, $"property '{local.Name}' is required here but optional at the origin"));
            }
        }
    }

    static void ValidateCollisions(
        SemanticApplicationContext context,
        OriginContractsManifest origin,
        ILookup<string, SemanticEventContract> localEvents,
        HashSet<string> clrNames,
        HashSet<string> importedIds,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var id in origin.Events.Select(@event => @event.Id).Distinct(StringComparer.Ordinal))
        {
            foreach (var collision in localEvents[id].Where(@event => @event.Origin != origin.EventStore))
            {
                diagnostics.Add(Error(collision.Id, $"Event '{collision.Name}' has a Chronicle event type id also declared by an imported origin. Use distinct event type ids or remove the import."));
            }
            if (!importedIds.Add(id))
            {
                diagnostics.Add(Error(context.Application.Id, "More than one imported origin declares the same Chronicle event type id. Use distinct event type ids or remove an import."));
            }
        }

        foreach (var name in origin.Types.Concat(origin.Events.Select(@event => @event.Type)))
        {
            if (!clrNames.Add(name))
            {
                diagnostics.Add(Error(context.Application.Id, "An imported origin declares a CLR name already generated by the consumer or declared by another import. Use distinct CLR names or remove an import."));
            }
        }
    }

    static ArtifactRenderDiagnostic Mismatch(SemanticEventContract consumer, string reason) =>
        Error(consumer.Id, $"Event '{consumer.Name}' does not match the imported contract of '{consumer.Origin}': {reason}. Align the declaration or remove the import.");
}
