// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.CodeGeneration;

/// <summary>Renders query validation over the trusted command calendar context seam.</summary>
internal static class QueryCalendarRendering
{
    internal static RenderedFile Render(string rootNamespace) => new("GeneratedQueries/QueryCalendar.cs", $$"""
        // Copyright (c) Cratis. All rights reserved.
        // Licensed under the MIT license. See LICENSE file in the project root for full license information.

        using Cratis.Arc.Validation;
        using {{rootNamespace}}.GeneratedCommands;

        namespace {{rootNamespace}}.GeneratedQueries
        {
            internal static class QueryCalendar
            {
                internal static TimeZoneInfo Resolve(ICommandCalendarZones zones, string queryName, string member)
                {
                    var id = zones.Find(member);
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        throw new Unavailable($"Query '{queryName}' reads its calendar from $context.{member}, and the execution request supplies none.");
                    }
                    if (!TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) || (id != "UTC" && !zone.HasIanaId))
                    {
                        throw new Unavailable($"The calendar time zone '{id}' is not a known IANA time zone.");
                    }
                    return zone;
                }

                sealed class Unavailable(string message) : InvalidOperationException(message), IValidationFailure
                {
                    public ValidationResult ValidationResult => global::Cratis.Arc.Validation.ValidationResult.Error(Message);
                }
            }
        }
        """);
}
