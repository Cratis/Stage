// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host;

/// <summary>Reads the host-owned values for context calendars.</summary>
internal static class SemanticCalendarOptions
{
    internal static SemanticCalendarZones FromConfiguration(IConfiguration configuration)
    {
        var context = configuration.GetSection("Stage:Calendar:Context");
        var named = context.GetChildren().Where(member => !string.Equals(member.Key, "timeZone", StringComparison.OrdinalIgnoreCase) && member.Value is not null);
        return new(context["timeZone"], named.ToImmutableDictionary(member => member.Key, member => member.Value!, StringComparer.Ordinal));
    }
}
