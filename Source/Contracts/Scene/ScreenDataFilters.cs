// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>Resolves fixed screen data arguments from the semantic model, not the Scene bridge's data properties.</summary>
internal sealed class ScreenDataFilters(SemanticApplication application, Func<string, string> argumentName)
{
    readonly ILookup<string, (SemanticScreen Screen, string Path, string? Owner)> _screens = Screens(application).ToLookup(entry => entry.Screen.Name, StringComparer.Ordinal);
    readonly Dictionary<SemanticId, (SemanticKeyedQuery Query, string Owner)> _queries = application.Modules
        .SelectMany(module => Slices(module.Features, module.Name))
        .SelectMany(entry => entry.Slice.Queries.Select(query => (Query: query, Owner: $"{entry.Path}.{entry.Slice.Name}")))
        .ToDictionary(entry => entry.Query.Id);

    internal Bindings? ForScreen(string name, IReadOnlyList<string>? path, string? owner)
    {
        var fullPath = path is null ? null : string.Join('.', path);
        var screens = _screens[name].Where(entry => owner is not null && entry.Owner is not null ? entry.Owner == owner : fullPath is null || entry.Path == fullPath)
            .Select(entry => entry.Screen).ToArray();
        var filtered = screens.FirstOrDefault(screen => screen.Data.Any(data => !data.Filters.IsDefaultOrEmpty));
        if (filtered is null) return null;
        if (screens.Length != 1)
        {
            var data = filtered.Data.First(data => !data.Filters.IsDefaultOrEmpty);
            throw new InvalidScreenDataFilter(filtered, data.Query.ToString(), data.Filters[0].Filter.ToString(), "the Scene screen is ambiguous");
        }

        return new Bindings(filtered, [.. filtered.Data.Where(data => !data.Filters.IsDefaultOrEmpty).Select(data => Resolve(filtered, data))]);
    }

    static object? Scalar(SemanticValue value) => value switch
    {
        SemanticTextValue { Value.Length: > 0 } text => text.Value,
        SemanticBooleanValue boolean => boolean.Value,
        SemanticNumberValue number when BrowserPreserves(number.Value) => number.Value,
        _ => null
    };

    // The runtime parses the JSON with JavaScript Number before passing the argument to Arc.
    static bool BrowserPreserves(decimal number) =>
        decimal.TryParse(((double)number).ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var roundTrip) && roundTrip == number;

    static IEnumerable<(SemanticScreen Screen, string Path, string? Owner)> Screens(SemanticApplication application) => application.Screens
        .Select(screen => (screen, screen.Scope ?? string.Empty, (string?)null))
        .Concat(application.Modules.SelectMany(module => Slices(module.Features, module.Name))
            .SelectMany(entry => entry.Slice.Screens.Select(screen => (screen, entry.Path, (string?)$"{entry.Path}.{entry.Slice.Name}"))));

    static IEnumerable<(SemanticSlice Slice, string Path)> Slices(IEnumerable<SemanticFeature> features, string parent) => features.SelectMany(feature =>
    {
        var path = $"{parent}.{feature.Name}";
        return feature.Slices.Select(slice => (slice, path)).Concat(Slices(feature.Features, path));
    });

    Binding Resolve(SemanticScreen screen, SemanticScreenData data)
    {
        if (!_queries.TryGetValue(data.Query, out var target))
        {
            throw new InvalidScreenDataFilter(screen, data.Query.ToString(), data.Filters[0].Filter.ToString(), "the query could not be resolved");
        }

        var query = target.Query;
        var arguments = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var assignment in data.Filters)
        {
            var filter = query.Filters.FirstOrDefault(filter => filter.Id == assignment.Filter) ??
                throw new InvalidScreenDataFilter(screen, query.Name, assignment.Filter.ToString(), "the query does not declare it");
            var value = Scalar(assignment.Value) ??
                throw new InvalidScreenDataFilter(screen, query.Name, filter.Name, "the frontend cannot send the value as a scalar query argument");
            if (!arguments.TryAdd(argumentName(filter.Name), value))
            {
                throw new InvalidScreenDataFilter(screen, query.Name, filter.Name, "the wire argument is already fixed by another filter");
            }
        }

        return new(query.Name, $"{target.Owner}.{query.Name}", data.By, arguments);
    }

    internal sealed class Bindings(SemanticScreen screen, Binding[] bindings)
    {
        readonly HashSet<Binding> _attached = [];

        internal IReadOnlyDictionary<string, object>? ForData(string? queryName, string? by)
        {
            var matching = bindings.Where(binding => NamesQuery(queryName, binding) && by == binding.By).ToArray();
            if (matching.Length == 0) return null;

            var binding = matching[0];
            if (matching.Length > 1 || !_attached.Add(binding))
            {
                throw Failure(binding, "the Scene data declaration is ambiguous");
            }

            return binding.Arguments;
        }

        internal void EnsureAttached()
        {
            if (bindings.FirstOrDefault(binding => !_attached.Contains(binding)) is { } missing)
            {
                throw Failure(missing, "the Scene data declaration could not be found");
            }
        }

        static bool NamesQuery(string? declared, Binding binding) =>
            declared is not null && (declared == binding.QualifiedQuery || binding.QualifiedQuery.EndsWith($".{declared}", StringComparison.Ordinal));

        InvalidScreenDataFilter Failure(Binding binding, string reason) => new(screen, binding.Query, string.Join(", ", binding.Arguments.Keys), reason);
    }

    internal sealed record Binding(string Query, string QualifiedQuery, string? By, IReadOnlyDictionary<string, object> Arguments);
}
