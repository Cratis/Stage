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
    /// <param name="diagnostics">The diagnostics to add to.</param>
    /// <returns>The event and type contracts matched to their consumer declarations.</returns>
    internal static (IReadOnlyDictionary<SemanticId, OriginContractEvent> Events, IReadOnlyDictionary<SemanticId, OriginContractDefinition> Types) Match(
        SemanticApplicationContext context,
        ImmutableArray<OriginContractsReference> references,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        var localEvents = context.Events.Values.ToLookup(SemanticOriginContractsExport.EventId, StringComparer.Ordinal);
        var foreignEvents = context.Events.Values.Where(@event => @event.Origin is not null).ToLookup(@event => @event.Origin, StringComparer.Ordinal);
        var clrNames = context.GeneratedTypes.Select(type => $"{type.Namespace}.{type.Name}").ToHashSet(StringComparer.Ordinal);
        var importedIds = new HashSet<string>(StringComparer.Ordinal);
        var matches = new Dictionary<SemanticId, OriginContractEvent>();
        var types = new Dictionary<SemanticId, OriginContractDefinition>();
        foreach (var reference in references)
        {
            var origin = reference.Manifest;
            var consumers = foreignEvents[origin.EventStore];
            var declaredOrigin = consumers.FirstOrDefault()?.Origin;
            if (declaredOrigin is null)
            {
                diagnostics.Add(Error(context.Application.Id, "An origin contracts import is not used by any foreign event. Remove the unused import."));
            }
            if (origin.Version != OriginContractsManifest.CurrentVersion)
            {
                WarnAboutLegacyMarkings(context.Application.Id, declaredOrigin, diagnostics);
            }

            var contracts = origin.Events.ToDictionary(@event => (@event.Id, @event.Generation));
            var described = origin.Definitions.IsDefault ? [] : origin.Definitions;
            var definitions = described.ToDictionary(definition => definition.Type, StringComparer.Ordinal);
            foreach (var consumer in consumers)
            {
                var key = (Id: SemanticOriginContractsExport.EventId(consumer), Generation: consumer.Revision.Value);
                if (!contracts.TryGetValue(key, out var contract))
                {
                    diagnostics.Add(Mismatch(consumer, $"event type id '{key.Id}' at generation {key.Generation} is missing"));
                    continue;
                }

                if (origin.Version == OriginContractsManifest.ScalarVersion) ValidateLegacyKinds(consumer, contract, diagnostics);
                ValidateProperties(context, consumer, contract, definitions, types, diagnostics);
                matches.Add(consumer.Id, contract);
            }

            ValidateCollisions(context, origin, localEvents, clrNames, importedIds, diagnostics);
        }
        return (matches, types);
    }

    /// <summary>Refuses rendering with an incompatible or unsupported origin import.</summary>
    /// <param name="owner">The affected event or application.</param>
    /// <param name="message">The reason and corrective action.</param>
    /// <returns>The blocking renderer diagnostic.</returns>
    internal static ArtifactRenderDiagnostic Error(SemanticId owner, string message) =>
        new("STAGE-IMPORT-001", ArtifactRenderDiagnosticSeverity.Error, message, owner);

    static void WarnAboutLegacyMarkings(SemanticId owner, string? declaredOrigin, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var source = declaredOrigin is null ? "The imported origin contracts manifest" : $"The origin contracts manifest of '{declaredOrigin}'";
        diagnostics.Add(new(
            "STAGE-IMPORT-002",
            ArtifactRenderDiagnosticSeverity.Warning,
            $"{source} does not state the compliance marking of its values, so the markings cannot be checked.",
            owner));
    }

    static bool IsScalar(string kind) =>
        string.Equals(kind, "primitive", StringComparison.Ordinal) || string.Equals(kind, "concept", StringComparison.Ordinal);

    static void ValidateLegacyKinds(SemanticEventContract consumer, OriginContractEvent contract, List<ArtifactRenderDiagnostic> diagnostics)
    {
        foreach (var property in contract.Properties.Where(property => !IsScalar(property.Kind)))
        {
            diagnostics.Add(Mismatch(consumer, $"property '{property.Name}' is a {property.Kind} at the origin, which the version 1 manifest does not describe; render the origin again with a current Stage"));
        }
    }

    static void ValidateProperties(
        SemanticApplicationContext context,
        SemanticEventContract consumer,
        OriginContractEvent contract,
        IReadOnlyDictionary<string, OriginContractDefinition> definitions,
        Dictionary<SemanticId, OriginContractDefinition> types,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        var pending = new Queue<(SemanticProperty Local, OriginContractProperty Origin, string Path, bool InsideComposite)>();
        var visited = new HashSet<(SemanticId, string)>();
        Enqueue(consumer.Properties, contract.Properties, string.Empty);
        while (pending.TryDequeue(out var entry))
        {
            var (local, origin, path, insideComposite) = entry;
            var type = local.Type;
            var declared = SemanticOriginContractsExport.Property(local, context);
            var (definition, typePath) = MatchProperty(declared, origin, path, definitions, Refuse);

            // Direct scalar concepts are reconstructed by the consumer; members of imported composites and imported enums are not.
            var replacesConcept = insideComposite || definition?.Kind == "enum";
            if (replacesConcept && context.Concepts.GetValueOrDefault(type.Target) is { Compliance: not null } concept &&
                UnconfirmedMarkings(declared, origin) is { } reason)
            {
                Refuse(typePath, $"would replace protected concept '{concept.Name}', but {reason}");
                continue;
            }
            if (definition is null) continue;

            if (!types.TryAdd(type.Target, definition) && types[type.Target].Type != definition.Type)
            {
                Refuse(typePath, $"would use both imported types '{types[type.Target].Type}' and '{definition.Type}' for the same declaration");
            }
            if (!visited.Add((type.Target, definition.Type))) continue;

            if (definition.Kind == "composite") Enqueue(context.Types[type.Target].Properties, definition.Properties, typePath);
            else ValidateEnum(context.Concepts[type.Target], definition, reason => Refuse(typePath, reason));
        }

        void Enqueue(ImmutableArray<SemanticProperty> local, ImmutableArray<OriginContractProperty> origin, string parent)
        {
            var properties = origin.ToDictionary(property => property.Name, StringComparer.Ordinal);
            foreach (var property in local)
            {
                var path = parent is "" ? property.Name : $"{parent}.{property.Name}";
                if (properties.TryGetValue(property.Name, out var atOrigin)) pending.Enqueue((property, atOrigin, path, parent.Length > 0));
                else Refuse(path, "is missing at the origin");
            }
        }

        void Refuse(string path, string reason) => diagnostics.Add(Mismatch(consumer, $"property '{path}' {reason}"));
    }

    static (OriginContractDefinition? Definition, string Path) MatchProperty(
        OriginContractProperty declared,
        OriginContractProperty origin,
        string path,
        IReadOnlyDictionary<string, OriginContractDefinition> definitions,
        Action<string, string> refuse)
    {
        if (LegacyShape(origin, definitions.Count)) return (null, path);

        if (declared.Kind == "collection" && origin.Kind == "collection")
        {
            if (!declared.Optional && origin.Optional) refuse(path, "is required here but optional at the origin");
            origin = origin.AsElement();
            declared = declared.AsElement();
            path += "[]";
        }

        ValidateMarkings(declared, origin, path, refuse);

        if (IsScalar(declared.Kind) && IsScalar(origin.Kind))
        {
            if (declared.Primitive != origin.Primitive) refuse(path, $"is {declared.Primitive} here and {origin.Primitive} at the origin");
            else if (!declared.Optional && origin.Optional) refuse(path, "is required here but optional at the origin");
            return (null, path);
        }
        if (declared.Kind != origin.Kind || origin.Type is null || !definitions.TryGetValue(origin.Type, out var definition))
        {
            refuse(path, $"is a {declared.Kind} here and a {origin.Kind} at the origin");
            return (null, path);
        }
        if (!declared.Optional && origin.Optional) refuse(path, "is required here but optional at the origin");
        if (LastName(declared.Type!) == LastName(definition.Type)) return (definition, path);
        refuse(path, $"names type '{LastName(declared.Type!)}' here and '{LastName(definition.Type)}' at the origin");
        return (null, path);
    }

    static void ValidateMarkings(OriginContractProperty declared, OriginContractProperty origin, string path, Action<string, string> refuse)
    {
        // Unknown markings are warned about once for the whole import.
        if (origin.Compliance.IsDefaultOrEmpty) return;
        var missing = origin.Compliance.Except(declared.Compliance, StringComparer.Ordinal).ToArray();
        if (missing.Length != 0) refuse(path, $"is marked {string.Join(", ", missing)} at the origin and is not marked so here");
    }

    static string? UnconfirmedMarkings(OriginContractProperty declared, OriginContractProperty origin)
    {
        if (origin.Compliance.IsDefault) return "this version of the origin manifest cannot confirm its protection";
        var missing = declared.Compliance.Except(origin.Compliance, StringComparer.Ordinal).ToArray();
        return missing.Length == 0 ? null : $"the origin does not mark it {string.Join(", ", missing)}";
    }

    static bool LegacyShape(OriginContractProperty property, int definitionCount) => property.Kind switch
    {
        "collection" => property.Element is null,
        "enum" or "composite" => definitionCount == 0,
        _ => false
    };

    static void ValidateEnum(SemanticConcept concept, OriginContractDefinition definition, Action<string> refuse)
    {
        var origin = definition.Members.ToDictionary(member => member.Name, StringComparer.Ordinal);
        foreach (var member in SemanticEnumMembers.Effective(concept))
        {
            if (!origin.Remove(member.Name, out var match)) refuse($"member '{member.Name}' is missing at the origin");
            else if (member.Value != match.Value) refuse($"member '{member.Name}' is {member.Value} here and {match.Value} at the origin");
        }
        foreach (var member in origin.Keys) refuse($"has an extra member '{member}' at the origin");
    }

    static string LastName(string name) => name[(name.LastIndexOf('.') + 1)..];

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
