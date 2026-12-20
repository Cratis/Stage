// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace Cratis.Stage.Contracts.Scene;

[SuppressMessage("Design", "MA0182", Justification = "Used by the host and Cratis renderer through InternalsVisibleTo.")]
internal sealed class ScreenTitleBindings(ScreenDataLookup lookup, Func<string, string> propertyName)
{
    internal Binding? ForScreen(string name, IReadOnlyList<string>? path, string? owner)
    {
        if (lookup.ScreensNamed(name, path, owner) is not [var screen] ||
            screen.TitleFrom is not { } title ||
            lookup.Query(title.Data) is not { } target ||
            screen.Data.FirstOrDefault(data => data.Query == title.Data) is not { } source)
        {
            return null;
        }

        return new($"{target.Owner}.{target.Query.Name}", source.By, string.Join('.', title.Property.Split('.').Select(propertyName)));
    }

    internal sealed record Binding(string QualifiedQuery, string? By, string Property)
    {
        internal string? ForData(string? query, string? by) =>
            by == By && ScreenDataLookup.NamesQuery(query, QualifiedQuery) ? Property : null;
    }
}
