// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Scene;

internal sealed class ScreenDataLookup(SemanticApplication application)
{
    readonly ILookup<string, (SemanticScreen Screen, string Path, string? Owner)> _screens = Screens(application).ToLookup(entry => entry.Screen.Name, StringComparer.Ordinal);
    readonly Dictionary<SemanticId, (SemanticKeyedQuery Query, string Owner)> _queries = application.Modules
        .SelectMany(module => Slices(module.Features, module.Name))
        .SelectMany(entry => entry.Slice.Queries.Select(query => (Query: query, Owner: $"{entry.Path}.{entry.Slice.Name}")))
        .ToDictionary(entry => entry.Query.Id);

    internal static bool NamesQuery(string? declared, string qualifiedQuery) =>
        declared is not null && (declared == qualifiedQuery || qualifiedQuery.EndsWith($".{declared}", StringComparison.Ordinal));

    internal SemanticScreen[] ScreensNamed(string name, IReadOnlyList<string>? path, string? owner)
    {
        var fullPath = path is null ? null : string.Join('.', path);
        return [.. _screens[name].Where(entry => owner is not null && entry.Owner is not null ? entry.Owner == owner : fullPath is null || entry.Path == fullPath)
            .Select(entry => entry.Screen)];
    }

    internal (SemanticKeyedQuery Query, string Owner)? Query(SemanticId id) => _queries.TryGetValue(id, out var target) ? target : null;

    static IEnumerable<(SemanticScreen Screen, string Path, string? Owner)> Screens(SemanticApplication application) => application.Screens
        .Select(screen => (screen, screen.Scope ?? string.Empty, (string?)null))
        .Concat(application.Modules.SelectMany(module => Slices(module.Features, module.Name))
            .SelectMany(entry => entry.Slice.Screens.Select(screen => (screen, entry.Path, (string?)$"{entry.Path}.{entry.Slice.Name}"))));

    static IEnumerable<(SemanticSlice Slice, string Path)> Slices(IEnumerable<SemanticFeature> features, string parent) => features.SelectMany(feature =>
    {
        var path = $"{parent}.{feature.Name}";
        return feature.Slices.Select(slice => (slice, path)).Concat(Slices(feature.Features, path));
    });
}
