// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Naming;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Limits use of imported shared CLR types to the artifacts that name them explicitly.</summary>
internal static class SemanticImportedTypeUses
{
    internal static IEnumerable<ArtifactRenderDiagnostic> Refused(
        SemanticApplicationContext context,
        IReadOnlyDictionary<SemanticId, OriginContractDefinition> imports,
        IReadOnlyDictionary<SemanticId, OriginContractEvent> importedEvents)
    {
        if (imports.Count == 0) yield break;
        var affected = ContainingTypes(context, imports);
        var properties = context.Events.Values.SelectMany(@event => @event.Properties).Concat(context.Types.Values.SelectMany(type => type.Properties))
            .Where(property => affected.ContainsKey(property.Type.Target))
            .ToDictionary(property => property.Id, property => affected[property.Type.Target]);
        var events = context.Events.Values.Where(@event => @event.Properties.Any(property => properties.ContainsKey(property.Id)))
            .ToDictionary(@event => @event.Id);

        // The member-preserving index includes declaration identities; they do not consume the type.
        var uses = new SemanticDependencyIndex(context, preserveMembers: true).Edges
            .Where(edge => edge.Member is not ("SemanticConcept.Id" or "SemanticCompositeType.Id" or "SemanticProperty.Id"));
        foreach (var edge in uses)
        {
            if (affected.TryGetValue(edge.Dependency, out var type) && !CanNameType(context, edge, events))
            {
                yield return Error(edge, type);
            }
            else if (properties.TryGetValue(edge.Dependency, out type) && !CanUseProperty(context, edge))
            {
                yield return Error(edge, type);
            }
            else if (events.TryGetValue(edge.Dependency, out var @event) && !CanUseEvent(context, edge))
            {
                yield return RefusedEvent(@event, $"{edge.Member} of '{edge.Dependent}'");
            }
        }

        var slices = context.AllSlices.Select(located => located.Slice).ToArray();
        foreach (var (id, construct) in slices.SelectMany(SemanticImportedEventUses.BodyUses)
            .Concat(SemanticImportedEventUses.ApplicationUses(context.Application)).Distinct())
        {
            if (events.TryGetValue(id, out var @event)) yield return RefusedEvent(@event, construct);
        }
        foreach (var @event in events.Values.Where(@event => !importedEvents.ContainsKey(@event.Id) && (@event.Origin is not null || @event.Visibility == SemanticEventVisibility.Public)))
        {
            var type = @event.Properties.Select(property => property.Type.Target).First(affected.ContainsKey);
            yield return SemanticOriginContracts.Error(@event.Id, $"Imported shared type '{affected[type].Type}' cannot be used in the declaration of event '{@event.Name}'.");
        }
        var wrappers = affected.Keys.Where(id => !imports.ContainsKey(id)).Select(id => context.Types[id]);
        foreach (var diagnostic in Bodies(context, imports.Values, wrappers)) yield return diagnostic;
    }

    static Dictionary<SemanticId, OriginContractDefinition> ContainingTypes(
        SemanticApplicationContext context,
        IReadOnlyDictionary<SemanticId, OriginContractDefinition> imports)
    {
        var containing = new Dictionary<SemanticId, OriginContractDefinition>(imports);
        var dependents = context.Types.Values.SelectMany(type => type.Properties.Select(property => (property.Type.Target, type.Id)))
            .ToLookup(pair => pair.Target, pair => pair.Id);
        var pending = new Queue<SemanticId>(imports.Keys);
        while (pending.TryDequeue(out var id))
        {
            foreach (var dependent in dependents[id])
            {
                if (containing.TryAdd(dependent, containing[id])) pending.Enqueue(dependent);
            }
        }
        return containing;
    }

    static bool CanNameType(SemanticApplicationContext context, SemanticDependencyEdge edge, Dictionary<SemanticId, SemanticEventContract> events) =>
        edge.Kind is not (SemanticDependencyKind.TypedContext or SemanticDependencyKind.HistoricalEvent) &&
        edge.Member == "SemanticTypeReference.Target" && (context.Types.ContainsKey(edge.Dependent) || events.ContainsKey(edge.Dependent));

    static bool CanUseEvent(SemanticApplicationContext context, SemanticDependencyEdge edge) => edge.Kind switch
    {
        SemanticDependencyKind.TypedContext or SemanticDependencyKind.HistoricalEvent => false,
        SemanticDependencyKind.Specification => IsTranslationSpecification(context, edge.Dependent),
        _ => true
    };

    static bool CanUseProperty(SemanticApplicationContext context, SemanticDependencyEdge edge) =>
        edge.Kind is not (SemanticDependencyKind.TypedContext or SemanticDependencyKind.HistoricalEvent) &&
        (edge.Member == "SemanticCaptureMapping.TargetProperty" || IsTranslationSpecification(context, edge.Dependent));

    static bool IsTranslationSpecification(SemanticApplicationContext context, SemanticId owner) =>
        context.Specifications.TryGetValue(owner, out var specification) &&
        context.DeclaringSlice(owner).Slice is { Kind: SemanticSliceKind.Translate } slice &&
        specification is { When: null, WhenRedelivered: null, WhenAppended: { } append } &&
        (slice.Captures.Any(capture => capture.EventsSource?.Events.Contains(append.EventContract) == true) ||
            slice.Projections.Any(projection => projection.Scope?.From.Any(from => from.EventContract == append.EventContract) == true));

    static IEnumerable<ArtifactRenderDiagnostic> Bodies(
        SemanticApplicationContext context,
        IEnumerable<OriginContractDefinition> imports,
        IEnumerable<SemanticCompositeType> wrappers)
    {
        var importedNames = imports.Select(type => type.Type[(type.Type.LastIndexOf('.') + 1)..]).ToHashSet(StringComparer.Ordinal);
        var names = importedNames.Concat(wrappers.Select(type => Identifiers.ToPascalCase(type.Name))).ToHashSet(StringComparer.Ordinal);
        var request = context.Request;
        if (request.ImplementationRequirements.IsDefaultOrEmpty || request.ImplementationContents is not { } contents) yield break;
        foreach (var requirement in request.ImplementationRequirements)
        {
            // Admission owns the diagnostics for malformed attachment fields.
            if (requirement is not { RequirementId: { Length: > 0 } id } ||
                !SemanticImplementationBodySelector.IsTarget(requirement) ||
                contents.GetValueOrDefault(id) is not { } body)
            {
                continue;
            }

            var mentions = CSharpSyntaxTree.ParseText(body, CSharpParseOptions.Default.WithDocumentationMode(DocumentationMode.None))
                .GetRoot().DescendantTokens(descendIntoTrivia: true)
                .Where(token => token.IsKind(SyntaxKind.IdentifierToken) && names.Contains(token.ValueText))
                .Select(token => token.ValueText).Distinct(StringComparer.Ordinal);
            foreach (var name in mentions)
            {
                var type = importedNames.Contains(name) ? $"imported shared type '{name}'" : $"local composite '{name}' containing an imported shared type";
                yield return SemanticOriginContracts.Error(
                    requirement.Source?.SemanticId ?? context.Application.Id,
                    $"Implementation requirement '{requirement.RequirementId}' cannot name {type}.");
            }
        }
    }

    static ArtifactRenderDiagnostic Error(SemanticDependencyEdge edge, OriginContractDefinition type) =>
        SemanticOriginContracts.Error(edge.Dependent, $"Imported shared type '{type.Type}' cannot be used in {edge.Member} of '{edge.Dependent}'.");

    static ArtifactRenderDiagnostic RefusedEvent(SemanticEventContract @event, string construct) =>
        SemanticOriginContracts.Error(@event.Id, $"Event '{@event.Name}' carries an imported shared type and cannot be used in {construct}.");
}
