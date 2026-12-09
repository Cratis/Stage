// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Model.ContributionPoints;
using Cratis.Scene.Model.Elements;
using Cratis.Scene.Model.Elements.Panels;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Syntax;
using SceneScreens = Cratis.Scene.Model.Screens;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// Carries a screen table's <c>search</c> binding from the compiled model onto the Scene <c>core:table</c> it draws.
/// </summary>
/// <remarks>
/// The Scene conversion does not know the binding, so it is attached here, where both the live Stage and the generated application get their Scene from.
/// The table carries <c>search: { query, argument, fields, label }</c>: the query that narrows the table, the text argument the search box fills,
/// the read-model properties the matching condition looks in and the accessible label. A table is matched by the collection it shows and, when a
/// screen shows the same collection more than once, by its position among them.
/// </remarks>
internal static class TableSearches
{
    internal const string PropertyName = "search";

    internal static SceneApplication Attach(SceneApplication scene, ApplicationSyntax application)
    {
        var collector = new Collector();
        collector.VisitApplication(application);
        var queries = collector.Searches
            .Select(search => (search.Screen, search.Target, Search: Resolve(search, collector.Queries)))
            .Where(entry => entry.Search is not null)
            .ToArray();
        if (queries.Length == 0) return scene;

        var tables = queries.GroupBy(entry => (entry.Screen, entry.Target))
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Search!).ToArray());

        return scene with { Screens = [.. scene.Screens.Select(screen => With(screen, tables))] };
    }

    static SceneScreens.Screen With(SceneScreens.Screen screen, Dictionary<(string Screen, string Target), Dictionary<string, object?>[]> tables)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var content = screen.SlotContent.ToDictionary(slot => slot.Key, slot => (IReadOnlyList<SceneElement>)[.. slot.Value.Select(element => Rewrite(element, screen.Name, tables, seen))]);
        var contributions = screen.Contributions.Select(contribution => contribution with { Content = Rewrite(contribution.Content, screen.Name, tables, seen) }).ToArray();

        return screen with { SlotContent = content, Contributions = contributions };
    }

    static SceneElement Rewrite(SceneElement element, string screen, Dictionary<(string Screen, string Target), Dictionary<string, object?>[]> tables, Dictionary<string, int> seen)
    {
        var rewritten = element switch
        {
            ExternalComponent component => component with
            {
                Slots = component.Slots.ToDictionary(slot => slot.Key, slot => (IReadOnlyList<SceneElement>)[.. slot.Value.Select(child => Rewrite(child, screen, tables, seen))])
            },
            Panel panel => panel with { Children = [.. panel.Children.Select(child => Rewrite(child, screen, tables, seen))] },
            ContentControl control => control with { Content = Rewrite(control.Content, screen, tables, seen) },
            ItemsControl items => items with { ItemTemplate = Rewrite(items.ItemTemplate, screen, tables, seen) },
            _ => element
        };

        return rewritten is ExternalComponent table && string.Equals(table.ComponentName, "core:table", StringComparison.Ordinal) ? WithSearch(table, screen, tables, seen) : rewritten;
    }

    static ExternalComponent WithSearch(ExternalComponent table, string screen, Dictionary<(string Screen, string Target), Dictionary<string, object?>[]> tables, Dictionary<string, int> seen)
    {
        if (!table.Properties.TryGetValue(SceneElementProperties.TypeName, out var value) || value is not string target) return table;

        var position = seen.GetValueOrDefault(target);
        seen[target] = position + 1;
        if (!tables.TryGetValue((screen, target), out var searches) || position >= searches.Length) return table;

        var properties = table.Properties.ToDictionary(property => property.Key, property => property.Value, StringComparer.Ordinal);
        properties[PropertyName] = searches[position];

        // The route that serves the rows is the query the search narrows.
        if (properties.GetValueOrDefault("query") is null) properties["query"] = searches[position]["query"];
        return table with { Properties = properties };
    }

    static Dictionary<string, object?>? Resolve(Found found, IReadOnlyList<(IEnumerable<QuerySyntax> Slice, QuerySyntax Query)> queries)
    {
        var name = found.Search.Query.Split('.')[^1];
        var query = queries.Where(entry => entry.Slice == found.SliceQueries && entry.Query.Name == name).Select(entry => entry.Query).FirstOrDefault()
            ?? queries.Select(entry => entry.Query).FirstOrDefault(candidate => candidate.Name == name);
        if (query?.Filters.FirstOrDefault(filter => filter.Name == found.Search.Parameter)?.Matching is not { } matching) return null;

        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["query"] = query.Name,
            ["argument"] = found.Search.Parameter,
            ["fields"] = Fields(matching).Distinct(StringComparer.Ordinal).ToArray(),
            ["label"] = found.Search.Label
        };
    }

    static IEnumerable<string> Fields(ConditionSyntax condition) => condition switch
    {
        ComparisonConditionSyntax comparison => [comparison.Left],
        LogicalConditionSyntax logical => Fields(logical.Left).Concat(Fields(logical.Right)),
        _ => []
    };

    sealed record Found(string Screen, string Target, ScreenTableSearchSyntax Search, IEnumerable<QuerySyntax>? SliceQueries);

    sealed class Collector : ScreenplaySyntaxWalker
    {
        readonly List<Found> _searches = [];
        readonly List<(IEnumerable<QuerySyntax> Slice, QuerySyntax Query)> _queries = [];
        IEnumerable<QuerySyntax>? _slice;
        string? _screen;

        internal IReadOnlyList<Found> Searches => _searches;

        internal IReadOnlyList<(IEnumerable<QuerySyntax> Slice, QuerySyntax Query)> Queries => _queries;

        public override void VisitSlice(SliceSyntax syntax)
        {
            _slice = syntax.Queries;
            _queries.AddRange(syntax.Queries.Select(query => (syntax.Queries, query)));
            base.VisitSlice(syntax);
            _slice = null;
        }

        public override void VisitScreen(ScreenSyntax syntax)
        {
            _screen = syntax.Name;
            base.VisitScreen(syntax);
            _screen = null;
        }

        public override void VisitScreenTable(ScreenTableSyntax syntax)
        {
            if (_screen is not null && syntax.Search is { } search) _searches.Add(new(_screen, syntax.Target, search, _slice));
            base.VisitScreenTable(syntax);
        }
    }
}
