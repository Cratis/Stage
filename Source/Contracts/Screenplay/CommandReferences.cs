// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Syntax;

namespace Cratis.Stage.Contracts.Screenplay;

/// <summary>
/// Resolves identifier concepts to an unambiguous modeled list query, without planning its runtime route.
/// </summary>
internal sealed class CommandReferences
{
    internal const string UnusableChoiceCode = "STAGE-SCENE-REFERENCE-002";

    static readonly string[] _labelNames = ["name", "title", "displayName"];

    readonly SemanticApplication _application;
    readonly SemanticReadModel[] _models;
    readonly SemanticKeyedQuery[] _queries;
    readonly HashSet<SemanticId> _identifiers;
    readonly global::Cratis.Scene.Screenplay.ConversionDiagnostics? _diagnostics;
    readonly string _path;
    readonly SourceLocation _location;
    readonly IReadOnlyDictionary<string, (string Query, string Show)>? _choices;
    readonly Func<SemanticProperty, string> _choiceMemberName;

    internal CommandReferences(SemanticApplication application, global::Cratis.Scene.Screenplay.ConversionDiagnostics? diagnostics, string path, SourceLocation location, IReadOnlyDictionary<string, (string Query, string Show)>? choices = null, Func<SemanticProperty, string>? choiceMemberName = null)
    {
        _application = application;
        _diagnostics = diagnostics;
        _path = path;
        _location = location;
        _choices = choices;
        _choiceMemberName = choiceMemberName ?? (property => MemberName(property.Name));
        var slices = application.Modules.SelectMany(module => Slices(module.Features)).ToArray();
        _models = [.. slices.SelectMany(slice => slice.ReadModels)];
        _queries = [.. slices.SelectMany(slice => slice.Queries)];
        _identifiers = [.. slices.SelectMany(slice => slice.Commands.SelectMany(command => command.Properties))
            .Concat(_models.SelectMany(model => model.Properties).Where(property => property.IsIdentifier || IsQueryKey(property)))
            .Where(property => property.Type.Kind == SemanticTypeReferenceKind.Concept && (property.IsIdentifier || IsQueryKey(property)))
            .Select(property => property.Type.Target)];
    }

    internal JsonObject? For(PropertySyntax property)
    {
        if (_choices?.TryGetValue(property.Name, out var choice) == true)
        {
            return Explicit(property, choice);
        }

        if (property.IsIdentifier || property.Type.IsCollection) return null;
        var concept = _application.Concepts.SingleOrDefault(concept => concept.Name == property.Type.Name);
        if (concept is null || !_identifiers.Contains(concept.Id)) return null;

        var models = ModelsFor(concept);
        var pairs = models.SelectMany(model => _queries.Where(query => query.ReadModel == model.Id && CanList(query)).Select(query => (Model: model, Query: query))).ToArray();
        if (pairs.Length != 1)
        {
            Report(property.Name, concept, models, pairs.Select(pair => pair.Query));
            return null;
        }

        var pair = pairs[0];
        var key = Keys(pair.Model, concept.Id).Single();
        return new JsonObject { ["query"] = pair.Query.Name, ["value"] = MemberName(key.Name), ["label"] = MemberName(Label(pair.Model, key).Name) };
    }

    static bool CanList(SemanticKeyedQuery query) => query.Cardinality == SemanticQueryCardinality.Many
        && query.Argument?.Type.IsOptional != false
        && query.KeyParts.IsDefaultOrEmpty
        && query.Filters.All(filter => filter.Type.IsOptional);

    static string Names(IEnumerable<string> names) => string.Join(", ", names.DefaultIfEmpty("none"));

    static string MemberName(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    static IEnumerable<SemanticSlice> Slices(IEnumerable<SemanticFeature> features) => features.SelectMany(feature => feature.Slices.Concat(Slices(feature.Features)));

    JsonObject? Explicit(PropertySyntax property, (string Query, string Show) choice)
    {
        var queries = _queries.Where(query => query.Name == choice.Query).ToArray();
        if (!property.Type.IsCollection && queries is [var query] && CanList(query) &&
            ResolveChoice(property, query, choice.Show) is { } reference)
        {
            return reference;
        }

        _diagnostics?.Report(new(
            UnusableChoiceCode,
            DiagnosticSeverity.Warning,
            "reference picker",
            $"{_path}.{property.Name}",
            _location,
            $"Query '{choice.Query}' cannot supply a reference picker for '{property.Name}'. Keeping the text field."));
        return null;
    }

    JsonObject? ResolveChoice(PropertySyntax property, SemanticKeyedQuery query, string show)
    {
        var model = _models.FirstOrDefault(model => model.Id == query.ReadModel);
        if (model is null || ChoiceKey(model, property, query) is not { } key) return null;
        var label = model.Properties.FirstOrDefault(property => string.Equals(property.Name, show, StringComparison.OrdinalIgnoreCase));
        return new JsonObject
        {
            ["query"] = query.Name,
            ["value"] = _choiceMemberName(key),
            ["label"] = label is null ? MemberName(show) : _choiceMemberName(label)
        };
    }

    SemanticProperty? ChoiceKey(SemanticReadModel model, PropertySyntax property, SemanticKeyedQuery query)
    {
        var concept = _application.Concepts.SingleOrDefault(concept => concept.Name == property.Type.Name);
        if (concept is not null) return Keys(model, concept.Id) is [var match] ? match : null;
        return model.Properties.FirstOrDefault(property => property.Id == query.KeyProperty && !property.Type.IsCollection)
            ?? (model.Properties.Where(property => property.IsIdentifier && !property.Type.IsCollection).ToArray() is [var key] ? key : null);
    }

    SemanticReadModel[] ModelsFor(SemanticConcept concept)
    {
        var models = _models.Where(model => Keys(model, concept.Id).Length == 1).ToArray();
        var name = concept.Name.EndsWith("Id", StringComparison.Ordinal) ? concept.Name[..^2] : concept.Name;
        var preferred = models.Where(model => string.Equals(model.Name, name, StringComparison.OrdinalIgnoreCase)).ToArray();
        return preferred.Length > 0 ? preferred : models;
    }

    SemanticProperty[] Keys(SemanticReadModel model, SemanticId concept) =>
        [.. model.Properties.Where(property => property.Type.Kind == SemanticTypeReferenceKind.Concept && property.Type.Target == concept && !property.Type.IsCollection && (property.IsIdentifier || IsQueryKey(property)))];

    bool IsQueryKey(SemanticProperty property) => _queries.Any(query => query.KeyProperty == property.Id);

    SemanticProperty Label(SemanticReadModel model, SemanticProperty key)
    {
        var text = model.Properties.Where(property => !property.Type.IsCollection && IsText(property.Type)).ToArray();
        return _labelNames.Select(name => text.FirstOrDefault(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(property => property is not null) ?? text.FirstOrDefault(property => property.Id != key.Id) ?? key;
    }

    bool IsText(SemanticTypeReference type) => type.Kind == SemanticTypeReferenceKind.Primitive
        ? type.Primitive == SemanticPrimitiveType.Text
        : type.Kind == SemanticTypeReferenceKind.Concept && _application.Concepts.Any(concept => concept.Id == type.Target && concept.Primitive == SemanticPrimitiveType.Text);

    void Report(string property, SemanticConcept concept, SemanticReadModel[] models, IEnumerable<SemanticKeyedQuery> candidates)
    {
        var queries = candidates.Select(query => query.Name).ToArray();
        var seen = _queries.Where(query => models.Any(model => model.Id == query.ReadModel)).Select(query => query.Name);
        _diagnostics?.Report(new(
            "STAGE-SCENE-REFERENCE-001",
            DiagnosticSeverity.Information,
            "reference picker",
            $"{_path}.{property}",
            _location,
            $"Identifier concept '{concept.Name}' has {queries.Length} eligible reference pairs. Read models: {Names(models.Select(model => model.Name))}; queries: {Names(seen)}. Keeping the text field."));
    }
}
