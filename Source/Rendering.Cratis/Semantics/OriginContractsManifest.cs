// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Naming.Imports;
using Microsoft.CodeAnalysis.CSharp;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// The versioned description of the public contract types written by an origin application.
/// </summary>
/// <param name="Version">The manifest format version.</param>
/// <param name="EventStore">The event store declared on the origin contracts assembly.</param>
/// <param name="Project">The contracts project file name without a directory.</param>
/// <param name="Types">The qualified names of the common types in the contracts project.</param>
/// <param name="Events">The public events in the contracts project.</param>
internal sealed record OriginContractsManifest(
    int Version,
    string EventStore,
    string Project,
    ImmutableArray<string> Types,
    ImmutableArray<OriginContractEvent> Events)
{
    /// <summary>The version supported by both the writer and the reader.</summary>
    internal const int CurrentVersion = 1;

    /// <summary>The maximum UTF-8 size of an imported manifest.</summary>
    internal const int MaxBytes = 1024 * 1024;

    /// <summary>The JSON rules shared by the manifest and profile representations.</summary>
    internal static readonly JsonSerializerOptions StrictJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 16
    };

    const int MaxEvents = 4096;
    const int MaxTypes = 4096;
    const int MaxProperties = 256;

    static readonly UTF8Encoding _utf8 = new(false, true);
    static readonly JsonSerializerOptions _indented = new(StrictJson) { WriteIndented = true, NewLine = "\n" };

    /// <summary>Hashes the property list in constructor order.</summary>
    /// <param name="properties">The constructor properties.</param>
    /// <returns>The lowercase shape digest.</returns>
    internal static string Shape(ImmutableArray<OriginContractProperty> properties) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(properties, StrictJson)));

    /// <summary>Parses and validates untrusted manifest text within the import limits.</summary>
    /// <param name="text">The manifest text.</param>
    /// <param name="manifest">The canonical manifest, if valid.</param>
    /// <returns>Whether the manifest was accepted.</returns>
    internal static bool TryRead(string? text, [NotNullWhen(true)] out OriginContractsManifest? manifest)
    {
        manifest = null;
        if (text is null || text.Length > MaxBytes) return false;
        try
        {
            if (_utf8.GetByteCount(text) > MaxBytes) return false;
            var candidate = JsonSerializer.Deserialize<OriginContractsManifest>(_utf8.GetBytes(text), StrictJson);
            if (candidate?.IsValid() != true) return false;
            manifest = candidate.Canonical();
            return true;
        }
        catch (Exception exception) when (exception is JsonException or EncoderFallbackException or InvalidGeneratedIdentifier)
        {
            return false;
        }
    }

    /// <summary>Writes the canonical manifest artifact as readable JSON with LF line endings.</summary>
    /// <returns>The artifact text.</returns>
    internal string Write() => JsonSerializer.Serialize(Canonical(), _indented) + '\n';

    /// <summary>Lists every type the contracts project declares, for binding the names that generated files refer to.</summary>
    /// <returns>The declared types.</returns>
    internal IEnumerable<GeneratedTypeName> TypeNames() => Types.Concat(Events.Select(@event => @event.Type)).Distinct(StringComparer.Ordinal)
        .Select(name => new GeneratedTypeName(CatalogNames.Parent(name), name[(name.LastIndexOf('.') + 1)..]));

    /// <summary>Orders the type and event inventories while preserving constructor order.</summary>
    /// <returns>The canonical manifest.</returns>
    internal OriginContractsManifest Canonical() => this with
    {
        Types = [.. Types.Order(StringComparer.Ordinal)],
        Events = [.. Events.OrderBy(@event => @event.Id, StringComparer.Ordinal).ThenBy(@event => @event.Generation)]
    };

    /// <summary>Checks the decoded manifest before it is used by the planner.</summary>
    /// <returns>Whether it is supported, well-formed and within the import limits.</returns>
    internal bool IsValid()
    {
        if (Version != CurrentVersion || !IsText(EventStore) || !IsProjectName(Project) ||
            Types.IsDefault || Types.Length > MaxTypes || Events.IsDefault || Events.Length > MaxEvents)
        {
            return false;
        }

        var types = new HashSet<string>(StringComparer.Ordinal);
        if (Types.Any(type => !IsClrName(type) || !types.Add(type))) return false;
        var names = new HashSet<string>(types, StringComparer.Ordinal);
        var events = new HashSet<(string Id, uint Generation)>();
        return Events.All(@event => @event is not null && IsText(@event.Id) && @event.Generation > 0 &&
            IsClrName(@event.Type) && names.Add(@event.Type) && events.Add((@event.Id, @event.Generation)) &&
            ValidProperties(@event.Properties, types) && @event.Shape == Shape(@event.Properties)) &&
            JsonSerializer.SerializeToUtf8Bytes(this, StrictJson).Length <= MaxBytes;
    }

    static bool ValidProperties(ImmutableArray<OriginContractProperty> properties, HashSet<string> types)
    {
        if (properties.IsDefault || properties.Length > MaxProperties) return false;
        var members = new HashSet<string>(StringComparer.Ordinal);
        return properties.All(property => property is not null && IsText(property.Name) &&
            ValidMember(Identifiers.ToPascalCase(property.Name), members) &&
            (property.Type is null || types.Contains(property.Type)) && ValidKind(property));
    }

    // Keep the manifest's raw property spelling; validate the emitted C# argument name separately.
    static bool ValidMember(string name, HashSet<string> members) => !name.Contains('.', StringComparison.Ordinal) && IsClrName(name) && members.Add(name);

    static bool ValidKind(OriginContractProperty property) => property.Kind switch
    {
        "primitive" => IsPrimitive(property.Primitive) && property.Type is null,
        "concept" or "enum" => IsPrimitive(property.Primitive) && property.Type is not null,
        "composite" => property.Primitive is null && property.Type is not null,
        "collection" => (property.Primitive is null || IsPrimitive(property.Primitive)) && (property.Primitive is not null || property.Type is not null),
        _ => false
    };

    static bool IsPrimitive(string? primitive) =>
        Enum.TryParse<SemanticPrimitiveType>(primitive, out var parsed) && Enum.IsDefined(parsed) && parsed.ToString() == primitive;

    static bool IsProjectName(string? project) => IsText(project) && project.Length > ".csproj".Length &&
        project.EndsWith(".csproj", StringComparison.Ordinal) && !project.Any("/\\:$%@*?;<>\"|".Contains);

    static bool IsClrName(string? name) => IsText(name) && !name.Any(character => char.IsSurrogate(character) || char.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.Format) &&
        name.Split('.').All(part => part.Length > 0 && part[0] != '@' && SyntaxFacts.IsValidIdentifier(part) && SyntaxFacts.GetKeywordKind(part) == SyntaxKind.None);

    static bool IsText([NotNullWhen(true)] string? value) => !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
}
