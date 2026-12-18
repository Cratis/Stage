// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Identifies the events a command declares it can append, without deciding that it appends any.</summary>
internal static class SemanticCommandEventEntries
{
    internal static bool IsResultV2(SemanticCommand command) =>
        command.Handler is { ResultVersion: 2, PossibleEvents.IsDefaultOrEmpty: false } && command.Produces.IsEmpty;

    internal static ImmutableArray<SemanticProducedEvent> For(SemanticCommand command) =>
        IsResultV2(command) ? command.Handler!.PossibleEvents : command.Produces;
}
