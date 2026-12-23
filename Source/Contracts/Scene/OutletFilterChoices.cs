// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Scene.Model.Outlets;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Syntax;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// Makes an outlet filter that sets an enumeration query parameter a choice among the declared values.
/// </summary>
/// <remarks>
/// The Scene conversion leaves a filter's control unstated, which draws a search box. The values travel beside the application, keyed by
/// the query and parameter the filter sets, so the runtime can give each effective outlet of a screen its own choices. A filter with a
/// stated control, or one whose query reference does not resolve to exactly one query, is left as it is.
/// </remarks>
internal static class OutletFilterChoices
{
    internal const string PropertyName = "filterValues";

    internal static SceneApplication Attach(SceneApplication scene, ApplicationSyntax application)
    {
        var queries = application.Modules.SelectMany(module => module.Features.SelectMany(feature => Declared(feature, module.Name))).ToArray();
        var values = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var converted = Converted(scene, item =>
        {
            if (item is not OutletFilter { Control: null, Sets: { } sets } filter || ValuesOf(sets, queries, application) is not { } members)
            {
                return item;
            }

            values[$"{sets.Query}.{sets.Parameter}"] = members;
            return filter with { Control = FilterControl.Choice };
        });

        return values.Count == 0 ? scene : SceneWithSidecars.Of(converted) with { FilterValues = values };
    }

    internal static void Write(SceneApplication scene, JsonObject document)
    {
        if (scene is not SceneWithSidecars { FilterValues: { } filterValues }) return;

        var parameters = new JsonObject();
        foreach (var (parameter, members) in filterValues)
        {
            parameters[parameter] = new JsonArray([.. members.Select(member => JsonValue.Create(member))]);
        }
        document[PropertyName] = parameters;
    }

    static SceneApplication Converted(SceneApplication scene, Func<OutletItem, OutletItem> convert) => scene with
    {
        Layouts = [.. scene.Layouts.Select(layout => layout with { Outlets = layout.Outlets is null ? null : Outlets(layout.Outlets, convert) })],
        ScreenTemplates = [.. scene.ScreenTemplates.Select(template => template with { Outlets = template.Outlets is null ? null : Outlets(template.Outlets, convert) })],
        DialogTemplates = [.. scene.DialogTemplates.Select(template => template with { Outlets = template.Outlets is null ? null : Outlets(template.Outlets, convert) })],
        Screens = [.. scene.Screens.Select(screen => screen with { OutletContributions = screen.OutletContributions is null ? null : Contributions(screen.OutletContributions, convert) })],
        Navigation = scene.Navigation with
        {
            Application = scene.Navigation.Application with { Outlets = Outlets(scene.Navigation.Application.Outlets, convert) },
            Modules = [.. scene.Navigation.Modules.Select(module => module with
            {
                Refinements = module.Refinements is null ? null : Refinements(module.Refinements, convert),
                Contributions = module.Contributions is null ? null : Contributions(module.Contributions, convert)
            })]
        },
        OutletLevels = scene.OutletLevels is null ? null : [.. scene.OutletLevels.Select(level => level with
        {
            Outlets = level.Outlets is null ? null : Outlets(level.Outlets, convert),
            Refinements = level.Refinements is null ? null : Refinements(level.Refinements, convert),
            Contributions = level.Contributions is null ? null : Contributions(level.Contributions, convert)
        })]
    };

    static IReadOnlyList<Outlet> Outlets(IReadOnlyList<Outlet> outlets, Func<OutletItem, OutletItem> convert) =>
        [.. outlets.Select(outlet => outlet with { Defaults = [.. outlet.Defaults.Select(convert)] })];

    static IReadOnlyList<OutletRefinement> Refinements(IReadOnlyList<OutletRefinement> refinements, Func<OutletItem, OutletItem> convert) =>
        [.. refinements.Select(refinement => refinement with { Items = refinement.Items is null ? null : Items(refinement.Items, convert) })];

    static IReadOnlyList<OutletContribution> Contributions(IReadOnlyList<OutletContribution> contributions, Func<OutletItem, OutletItem> convert) =>
        [.. contributions.Select(contribution => contribution with { Items = Items(contribution.Items, convert) })];

    static IReadOnlyList<OutletItem> Items(IReadOnlyList<OutletItem> items, Func<OutletItem, OutletItem> convert) => [.. items.Select(convert)];

    static IReadOnlyList<string>? ValuesOf(QueryParameterReference sets, (string Path, QuerySyntax Query)[] queries, ApplicationSyntax application)
    {
        var matches = queries
            .Where(declared => declared.Path == sets.Query || declared.Path.EndsWith($".{sets.Query}", StringComparison.Ordinal))
            .Take(2)
            .ToArray();
        if (matches is not [var match]) return null;

        QueryParameterSyntax?[] parameters = [match.Query.By, .. match.Query.ByParts, .. match.Query.Filters];
        var type = parameters.FirstOrDefault(parameter => parameter?.Name == sets.Parameter)?.Type;
        if (type is not { IsCollection: false }) return null;

        var concept = application.Concepts.FirstOrDefault(candidate => candidate.IsEnum && candidate.Name == type.Name);
        return concept?.Values.Any() == true ? [.. concept.Values] : null;
    }

    static IEnumerable<(string Path, QuerySyntax Query)> Declared(FeatureSyntax feature, string parent)
    {
        var path = $"{parent}.{feature.Name}";
        return feature.Slices.SelectMany(slice => slice.Queries.Select(query => (Path: $"{path}.{slice.Name}.{query.Name}", Query: query)))
            .Concat(feature.Features.SelectMany(child => Declared(child, path)));
    }
}
