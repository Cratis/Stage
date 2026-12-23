// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.Realization;

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>
/// Describes one reason a list of origin contracts imports cannot be used.
/// </summary>
/// <param name="Kind">The reason.</param>
/// <param name="Import">The zero-based position of the import in the supplied list, or <see langword="null"/> when the problem concerns the whole list.</param>
/// <param name="Message">An explanation that never repeats the supplied path or manifest content.</param>
public sealed record OriginContractsImportProblem(OriginContractsImportProblemKind Kind, int? Import, string Message)
{
    /// <summary>
    /// Gets the diagnostic code a plan from sources reports for the same imports.
    /// </summary>
    public string Code { get; } = OriginContractsInput.InvalidImportCode;
}
