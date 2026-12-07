// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Diagnostics;

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>
/// The model's default locale could not be admitted against the catalog and host default.
/// </summary>
/// <param name="diagnostics">The located Screenplay diagnostics.</param>
public sealed class ModelDefaultLocaleRefused(ImmutableArray<Diagnostic> diagnostics) : Exception(
    string.Join(Environment.NewLine, diagnostics.Select(diagnostic => $"{DiagnosticSource(diagnostic)}: {diagnostic.Code}: {diagnostic.Message}")))
{
    /// <summary>
    /// Gets the original Screenplay diagnostics.
    /// </summary>
    public ImmutableArray<Diagnostic> Diagnostics { get; } = diagnostics;

    internal static string DiagnosticSource(Diagnostic diagnostic) =>
        $"{diagnostic.Location.Path}({diagnostic.Location.Line},{diagnostic.Location.Column})";
}
