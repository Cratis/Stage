// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Describes the public events and common types emitted in an application's contracts project.
/// </summary>
internal static class SemanticOriginContractsExport
{
    /// <summary>
    /// Creates the manifest beside the contracts project at application scope.
    /// </summary>
    /// <param name="context">The indexed application.</param>
    /// <returns>The manifest artifact.</returns>
    internal static PlannedArtifact Render(SemanticApplicationContext context)
    {
        var folder = context.ContractsFolder;
        var events = context.AllSlices.SelectMany(located => located.Slice.Events
            .Where(@event => context.EventContracts.ContainsEvent(@event.Id) && !context.OmittedOwners.Contains(@event.Id))
            .Select(@event => Event(@event, SliceNaming.Namespace(context.RootNamespace, located.Path), context)));
        var types = context.Concepts.Values.Where(concept => context.EventContracts.ContainsConcept(concept.Id) && !context.OmittedOwners.Contains(concept.Id))
            .Select(concept => CommonName(context, concept.Name))
            .Concat(context.Types.Values.Where(type => context.EventContracts.ContainsType(type.Id) && !context.OmittedOwners.Contains(type.Id))
                .Select(type => CommonName(context, type.Name)));
        var manifest = new OriginContractsManifest(OriginContractsManifest.CurrentVersion, context.Application.Name, $"{folder}.csproj", [.. types], [.. events]);
        return PlannedArtifact.CreateText($"{folder}/{folder}.json", manifest.Write(), [context.Application.Id]);
    }

    /// <summary>Returns the id Chronicle uses for an event with or without a stored name.</summary>
    /// <param name="event">The modeled event.</param>
    /// <returns>The stable event type id.</returns>
    internal static string EventId(SemanticEventContract @event) => @event.StoredName ?? Identifiers.ToPascalCase(@event.Name);

    /// <summary>Describes a property with both its semantic primitive and any declared CLR type.</summary>
    /// <param name="property">The modeled property.</param>
    /// <param name="context">The model that declares the property and any named types it uses.</param>
    /// <returns>The property description.</returns>
    internal static OriginContractProperty Property(SemanticProperty property, SemanticApplicationContext context)
    {
        var (kind, primitive, name) = PropertyType(property.Type, context);
        return new(property.Name, property.Type.IsCollection ? "collection" : kind, primitive, name, property.Type.IsOptional);
    }

    static OriginContractEvent Event(SemanticEventContract @event, string @namespace, SemanticApplicationContext context)
    {
        ImmutableArray<OriginContractProperty> properties = [.. @event.Properties.Select(property => Property(property, context))];
        return new(EventId(@event), @event.Revision.Value, $"{@namespace}.{Identifiers.ToPascalCase(@event.Name)}", OriginContractsManifest.Shape(properties), properties);
    }

    static (string Kind, string? Primitive, string? Type) PropertyType(SemanticTypeReference type, SemanticApplicationContext context) => type.Kind switch
    {
        SemanticTypeReferenceKind.Primitive => ("primitive", type.Primitive.ToString(), null),
        SemanticTypeReferenceKind.Concept => Concept(context.Concepts[type.Target], context),
        SemanticTypeReferenceKind.CompositeType => ("composite", null, CommonName(context, context.Types[type.Target].Name)),
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticTypeReferenceKind), type.Kind)
    };

    static (string Kind, string Primitive, string Type) Concept(SemanticConcept concept, SemanticApplicationContext context) =>
        (concept.Values.IsEmpty ? "concept" : "enum", concept.Primitive.ToString(), CommonName(context, concept.Name));

    static string CommonName(SemanticApplicationContext context, string name) => $"{context.CommonNamespace}.{Identifiers.ToPascalCase(name)}";
}
