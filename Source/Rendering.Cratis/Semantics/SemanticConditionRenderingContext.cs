// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Carries the property access context for a rendered condition.
/// </summary>
/// <param name="Properties">The command or triggering-event properties.</param>
/// <param name="Receiver">The default property receiver.</param>
/// <param name="Application">The indexed application.</param>
/// <param name="Accessor">An optional custom property accessor.</param>
/// <param name="Reads">The protected command reads that read-backed operands resolve against.</param>
/// <param name="Clock">The active command receipt instant, when clock operands are rendered.</param>
/// <param name="Calendar">The C# zone expression used for date projections.</param>
/// <param name="Presence">Whether a comparison of an optional property with null may be rendered. Only command productions allow it.</param>
/// <param name="CallerId">An optional expression for the caller identifier resolved before row narrowing.</param>
/// <param name="CallerUserName">An optional expression for the caller user name resolved before row narrowing.</param>
internal sealed record SemanticConditionRenderingContext(
    IReadOnlyList<SemanticProperty> Properties,
    string Receiver,
    SemanticApplicationContext Application,
    Func<SemanticProperty, string>? Accessor = null,
    SemanticReadScope? Reads = null,
    string? Clock = null,
    string Calendar = SemanticCommandClockRendering.UtcZone,
    bool Presence = false,
    string? CallerId = null,
    string? CallerUserName = null);
