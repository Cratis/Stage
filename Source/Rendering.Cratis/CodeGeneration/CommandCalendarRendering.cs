// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.CodeGeneration;

/// <summary>Renders the host-supplied calendar zone seam for commands.</summary>
internal static class CommandCalendarRendering
{
    internal static RenderedFile Render(string rootNamespace) => new("GeneratedCommands/CommandCalendar.cs", $$"""
        // Copyright (c) Cratis. All rights reserved.
        // Licensed under the MIT license. See LICENSE file in the project root for full license information.

        using Microsoft.Extensions.Configuration;
        using Microsoft.Extensions.DependencyInjection;
        using Microsoft.Extensions.DependencyInjection.Extensions;

        namespace {{rootNamespace}}.GeneratedCommands
        {
            /// <summary>Supplies trusted calendar zones for command context members.</summary>
            public interface ICommandCalendarZones
            {
                /// <summary>Finds the IANA zone for a context member, or returns null if it is not supplied.</summary>
                /// <param name="member">The Screenplay context member name.</param>
                /// <returns>The zone ID, if available.</returns>
                string? Find(string member);
            }

            internal sealed class ConfigurationCommandCalendarZones(IConfiguration configuration) : ICommandCalendarZones
            {
                public string? Find(string member) => configuration[$"Calendar:Context:{member}"];
            }

            internal sealed class CommandCalendarUnavailable(string message) : InvalidOperationException(message);

            internal static class CommandCalendar
            {
                internal static void Register(IServiceCollection services) =>
                    services.TryAddScoped<ICommandCalendarZones, ConfigurationCommandCalendarZones>();

                internal static void RegisterSpecification(IServiceCollection services, string member, string? zone) =>
                    services.AddScoped<ICommandCalendarZones>(_ => new SpecificationCalendarZone(member, zone));

                internal static TimeZoneInfo Resolve(ICommandCalendarZones zones, string commandName, string member)
                {
                    var id = zones.Find(member);
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        throw new CommandCalendarUnavailable($"Command '{commandName}' reads its calendar from $context.{member}, and the execution request supplies none.");
                    }
                    if (!TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) || !IsIanaId(id, zone))
                    {
                        throw new CommandCalendarUnavailable($"The calendar time zone '{id}' is not a known IANA time zone.");
                    }
                    return zone;
                }

                static bool IsIanaId(string id, TimeZoneInfo zone) => id == "UTC" || zone.HasIanaId;

                sealed class SpecificationCalendarZone(string member, string? zone) : ICommandCalendarZones
                {
                    public string? Find(string name) => name == member ? zone : null;
                }
            }
        }

        public partial class Program
        {
            static partial void RegisterCommandCalendars(IServiceCollection services) =>
                global::{{rootNamespace}}.GeneratedCommands.CommandCalendar.Register(services);
        }
        """);
}
