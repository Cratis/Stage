// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace Cratis.Stage.Rendering.Cratis.Scaffolding;

/// <summary>
/// Represents who may select a rehearsal, rendered for its Arc registration.
/// </summary>
/// <param name="Gates">The C# expressions of the availability gates a caller passes, every one of which must hold.</param>
/// <param name="Policy">The name of the Arc authorization policy a caller satisfies, or <see langword="null"/> when none is declared.</param>
/// <param name="Overrides">Who may override availability inside the rehearsal, or <see langword="null"/> when nobody may outside Development.</param>
internal sealed record RenderedRehearsalAccess(ImmutableArray<string> Gates, string? Policy, RenderedRehearsalOverrides? Overrides);

/// <summary>
/// Represents how far, and by whom, availability may be overridden inside a rehearsal, rendered for its Arc registration.
/// </summary>
/// <param name="Permission">The name of the Arc override permission: <c language="text">Narrow</c> or <c language="text">Widen</c>.</param>
/// <param name="Gates">The C# expressions of the availability gates a caller passes, every one of which must hold.</param>
/// <param name="Policy">The name of the Arc authorization policy a caller satisfies, or <see langword="null"/> when none is declared.</param>
internal sealed record RenderedRehearsalOverrides(string Permission, ImmutableArray<string> Gates, string? Policy);
