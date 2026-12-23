// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Cratis.Scene.Model.Forms;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Stage.Contracts.Scene;

namespace Cratis.Stage.Rendering.Cratis.Scene;

/// <summary>
/// Serializes a translated <see cref="SceneApplication"/> to canonical JSON.
/// </summary>
/// <remarks>
/// The emitted payload is a planned artifact, so two serializations of the same application have to be
/// byte-identical or the whole determinism guarantee is void. Serializer member order is a property of the
/// current type shape rather than a promise, so the object graph is re-emitted here with every property name
/// ordered ordinally, invariant formatting, and no indentation. Nothing about the payload depends on the host
/// culture, the clock, or the order the translation happened to visit things in.
/// </remarks>
public static class CanonicalSceneJson
{
    static readonly JsonSerializerOptions _readOptions = new()
    {
        // The payload is read by the Scene model in TypeScript, which declares its members in camel case and
        // discriminates an element structurally - `componentName` in the element - rather than by any emitted
        // type discriminator. Serialising .NET member names verbatim produces a document that parses and then
        // matches nothing: every screen would render empty, with no error to explain why.
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = null,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { PreserveFormPopulation } },

        // Each enumeration is spelled as the TypeScript Scene model spells it; see SceneEnumerationNaming.
        Converters = { new SceneEnumerationNaming() }
    };

    static readonly JsonWriterOptions _writeOptions = new()
    {
        Indented = false,
        SkipValidation = false
    };

    /// <summary>
    /// Serializes the translated application to canonical JSON.
    /// </summary>
    /// <param name="application">The translated Scene application.</param>
    /// <returns>The canonical JSON text.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="application"/> is <c language="csharp">null</c>.</exception>
    public static string Serialize(SceneApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);

        var node = JsonSerializer.SerializeToNode(application, _readOptions) ?? new JsonObject();
        PreserveLiteralNullValues(node);
        OmitEmptyComposition(node);
        CommandFieldChoices.Write(application, node.AsObject());
        OutletFilterChoices.Write(application, node.AsObject());
        return Write(node);
    }

    /// <summary>
    /// Converts a Scene model value to the canonical JSON shape the TypeScript Scene model reads.
    /// </summary>
    /// <param name="value">The value, such as an element or a form field.</param>
    /// <returns>The JSON node.</returns>
    internal static JsonNode? ToNode(object? value)
    {
        var node = JsonSerializer.SerializeToNode(value, _readOptions);
        PreserveLiteralNullValues(node);
        return node;
    }

    /// <summary>
    /// Writes a JSON node canonically: object members in ordinal order and no indentation, so the same document
    /// is always the same bytes.
    /// </summary>
    /// <param name="node">The node to write.</param>
    /// <returns>The canonical JSON text.</returns>
    internal static string Write(JsonNode? node)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, _writeOptions))
        {
            Write(node, writer);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Gets whether a document's toolbar buttons name a slice.
    /// </summary>
    /// <param name="document">The scene document.</param>
    /// <returns>True when one does.</returns>
    internal static bool NamesSlices(JsonNode document) => UsesSlices(document);

    // The form declaration types its source as the abstract base; retain the descriptor without a discriminator.
    static void PreserveFormPopulation(JsonTypeInfo type)
    {
        if (type.Type != typeof(PopulateSource)) return;
        type.PolymorphismOptions = new JsonPolymorphismOptions
        {
            UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FallBackToBaseType,
            DerivedTypes = { new JsonDerivedType(typeof(PopulateFromItem)), new JsonDerivedType(typeof(PopulateViaQuery)) }
        };
    }

    // An application that declares no exposures and no instance values serializes exactly as it did before the
    // composition ABI existed. Otherwise every released plan digest would move for an application that uses none of
    // it, and a digest that moves without a change to the application means nothing.
    static void OmitEmptyComposition(JsonNode node)
    {
        if (node is not JsonObject application)
        {
            return;
        }

        foreach (var name in (string[])[CompositionNames.Exposures, CompositionNames.InstanceContributions, CompositionNames.TemplateReferences, CompositionNames.SampleDataPacks, CompositionNames.BlueprintSampleDataPacks])
        {
            if (application[name] is JsonArray { Count: 0 })
            {
                application.Remove(name);
            }
        }

        // The same holds for navigation: an application that declares no navigation outlet and no module navigation serializes as
        // it did before navigation existed.
        if (application[CompositionNames.Navigation] is JsonObject navigation &&
            navigation["application"] is JsonObject { } applicationNavigation &&
            applicationNavigation["outlets"] is null or JsonArray { Count: 0 } &&
            applicationNavigation["logo"] is null &&
            navigation["modules"] is JsonArray { Count: 0 })
        {
            application.Remove(CompositionNames.Navigation);
        }

        // The structure is what navigation regions and toolbar slice buttons resolve against. An application that uses neither
        // serializes as it did before they existed, so its plan digest does not move for a member nothing reads.
        if (!application.ContainsKey(CompositionNames.Navigation) && !UsesSlices(application))
        {
            application.Remove(CompositionNames.Structure);
        }
    }

    static bool UsesSlices(JsonNode? node) => node switch
    {
        JsonObject o => o.Any(property => (property.Key == "slice" && property.Value is JsonValue value && value.TryGetValue<string>(out _))
            || (property.Key != CompositionNames.Structure && UsesSlices(property.Value))),
        JsonArray a => a.Any(UsesSlices),
        _ => false
    };

    static void PreserveLiteralNullValues(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                if (o.TryGetPropertyValue("kind", out var kind) && kind is JsonValue kindValue && kindValue.TryGetValue<string>(out var kindName) && kindName == "literal" && !o.ContainsKey("value"))
                {
                    o["value"] = null;
                }

                foreach (var property in o.ToList())
                {
                    PreserveLiteralNullValues(property.Value);
                }
                break;

            case JsonArray a:
                foreach (var item in a)
                {
                    PreserveLiteralNullValues(item);
                }
                break;
        }
    }

    static void Write(JsonNode? node, Utf8JsonWriter writer)
    {
        switch (node)
        {
            case JsonObject o:
                writer.WriteStartObject();
                foreach (var property in o.OrderBy(_ => _.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Key);
                    Write(property.Value, writer);
                }

                writer.WriteEndObject();
                break;

            case JsonArray a:
                writer.WriteStartArray();
                foreach (var item in a)
                {
                    Write(item, writer);
                }

                writer.WriteEndArray();
                break;

            case null:
                writer.WriteNullValue();
                break;

            default:
                node.WriteTo(writer);
                break;
        }
    }

    static class CompositionNames
    {
        public const string Exposures = "exposures";
        public const string InstanceContributions = "instanceContributions";
        public const string TemplateReferences = "templateReferences";
        public const string SampleDataPacks = "sampleDataPacks";
        public const string BlueprintSampleDataPacks = "blueprintSampleDataPacks";
        public const string Structure = "structure";
        public const string Navigation = "navigation";
    }
}
