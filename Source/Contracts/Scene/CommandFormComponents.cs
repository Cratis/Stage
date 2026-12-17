// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// The component names a Scene places a command form under.
/// </summary>
[SuppressMessage("Design", "MA0182", Justification = "Used by the Stage API and the Cratis renderer through InternalsVisibleTo.")]
internal static class CommandFormComponents
{
    /// <summary>
    /// The component name Stage places a command form under.
    /// </summary>
    internal const string Stage = "Stage:commandForm";

    /// <summary>
    /// Gets every component name a command form is placed under.
    /// </summary>
    internal static IReadOnlySet<string> Names { get; } = new HashSet<string>(["Cratis.Components:commandForm", "Cratis.Components.commandForm", Stage], StringComparer.Ordinal);
}
