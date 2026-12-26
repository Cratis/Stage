// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Diagnostics;

namespace Cratis.Stage.Rendering.Cratis.Renderers;

/// <summary>
/// The exception that is thrown when a legacy command production fills a required event property from an optional input that its own condition tests for presence.
/// </summary>
/// <param name="commandName">The authored command name.</param>
/// <param name="fullSlicePath">The full selected slice path.</param>
/// <param name="eventName">The produced event.</param>
/// <param name="eventProperty">The required event property.</param>
/// <param name="input">The optional command property mapped to it.</param>
/// <param name="location">The exact source location of the mapping.</param>
public class UnsupportedPresenceProduction(
    string commandName,
    string fullSlicePath,
    string eventName,
    string eventProperty,
    string input,
    SourceLocation location)
    : Exception(
        $"{DiagnosticCode}: Command '{commandName}' in slice '{fullSlicePath}' at {location.Path}({location.Line},{location.Column}) " +
        $"maps the optional input '{input}' to the required property '{eventProperty}' of event '{eventName}' in a production whose condition tests it for null. " +
        "The legacy Cratis renderer cannot fill the property from it. Render the compiled model instead, or make the event property optional.")
{
    /// <summary>
    /// The stable diagnostic code for the rejection.
    /// </summary>
    public const string DiagnosticCode = "STAGE-CRATIS-PRESENCE-001";

    /// <summary>
    /// Gets the authored command name.
    /// </summary>
    public string CommandName { get; } = commandName;

    /// <summary>
    /// Gets the full selected slice path.
    /// </summary>
    public string FullSlicePath { get; } = fullSlicePath;

    /// <summary>
    /// Gets the produced event.
    /// </summary>
    public string EventName { get; } = eventName;

    /// <summary>
    /// Gets the required event property.
    /// </summary>
    public string EventProperty { get; } = eventProperty;

    /// <summary>
    /// Gets the optional command property mapped to it.
    /// </summary>
    public string Input { get; } = input;

    /// <summary>
    /// Gets the exact source location of the mapping.
    /// </summary>
    public SourceLocation Location { get; } = location;
}
