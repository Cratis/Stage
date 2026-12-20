// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Conformance;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;

// Project the comparison graph only. Structural keys must see the projected names as well as the name fields.
internal static class round_trip_specifications
{
    public static NormalizedSemanticModel Normalize(ExecutableSemanticModel model) => SemanticModelNormalizer.Normalize(
        ExecutableSemanticModel.Create(model.LanguageVersion, model.SemanticVersion, Project(model.Application)));

    public static SemanticApplication Project(SemanticApplication application)
    {
        var concepts = application.Concepts.ToDictionary(concept => concept.Id, concept => concept.Primitive);
        return application with
        {
            Modules = [.. application.Modules.Select(module => module with { Features = [.. module.Features.Select(feature => Project(feature, concepts))] })]
        };
    }

    static SemanticFeature Project(SemanticFeature feature, IReadOnlyDictionary<SemanticId, SemanticPrimitiveType> concepts) => feature with
    {
        Features = [.. feature.Features.Select(child => Project(child, concepts))],
        Slices = [.. feature.Slices.Select(slice => Project(slice, concepts))]
    };

    static SemanticSlice Project(SemanticSlice slice, IReadOnlyDictionary<SemanticId, SemanticPrimitiveType> concepts)
    {
        var names = slice.Specifications.ToLookup(specification => RenderedIdentifier(specification.Name), StringComparer.Ordinal);
        return slice with
        {
            Specifications = [.. slice.Specifications.Select(specification =>
            {
                var name = RenderedIdentifier(specification.Name);
                var projected = WithoutRedundantSources(specification, slice, concepts);

                // A collision in a slice cannot identify a unique scenario in generated C#.
                return names[name].Skip(1).Any() ? projected : projected with { Name = name };
            })]
        };
    }

    static string RenderedIdentifier(string name)
    {
        try
        {
            return Identifiers.ToPascalCase(name);
        }
        catch (InvalidGeneratedIdentifier)
        {
            return name;
        }
    }

    static SemanticSpecification WithoutRedundantSources(
        SemanticSpecification specification, SemanticSlice slice, IReadOnlyDictionary<SemanticId, SemanticPrimitiveType> concepts)
    {
        if (specification.When is not { } when || specification.ThenEvents.IsEmpty || specification.ThenEventsInAnyOrder ||
            specification.ThenDenied || !specification.ThenErrors.IsEmpty || !specification.ThenInvocations.IsEmpty ||
            (when.EventSource is null && specification.ThenEvents.All(expected => expected.EventSource is null)))
        {
            return specification;
        }


        var command = slice.Commands.SingleOrDefault(command => command.Id == when.Command);
        if (command is null || command.Produces.Length != specification.ThenEvents.Length ||
            !command.Produces.Zip(specification.ThenEvents).All(pair =>
                UsesDefaultSource(command, when, pair.First, pair.Second, concepts)))
        {
            return specification;
        }

        return specification with
        {
            When = when with { EventSource = null },
            ThenEvents = [.. specification.ThenEvents.Select(expected => expected with { EventSource = null })]
        };
    }

    // Screenplay binds an omitted `for` to null, not to a fixture. Stage's ordered append assertions
    // use the typed destination value either way: renderable sources are indistinguishable only if
    // every authored source matches the same command input the renderer would otherwise assert.
    static bool UsesDefaultSource(
        SemanticCommand command,
        SemanticSpecificationCommand when,
        SemanticProducedEvent produced,
        SemanticSpecificationEvent expected,
        IReadOnlyDictionary<SemanticId, SemanticPrimitiveType> concepts)
    {
        if (produced.When is not null || produced.EventContract != expected.EventContract ||
            (produced.Destination ?? command.Destination?.Value) is not SemanticResolvedExpression
            { Root: SemanticExpressionRootKind.Command, Source: SemanticExpressionSourceKind.Property } destination ||
            command.Properties.SingleOrDefault(property => property.Id == destination.Target) is not { IsGenerated: false } property ||
            when.Values.SingleOrDefault(input => input.TargetProperty == destination.Target)?.Value is not SemanticTextValue value)
        {
            return false;
        }

        var primitive = property.Type.Kind switch
        {
            SemanticTypeReferenceKind.Primitive => property.Type.Primitive,
            SemanticTypeReferenceKind.Concept => concepts.GetValueOrDefault(property.Type.Target),
            _ => SemanticPrimitiveType.Unknown
        };
        if (primitive is not (SemanticPrimitiveType.Text or SemanticPrimitiveType.Uuid)) return false;

        var source = new SemanticEventSourceIdentity(property.Type, value);
        return (when.EventSource is null || when.EventSource == source) &&
            (expected.EventSource is null || expected.EventSource == source);
    }
}
