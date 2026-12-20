// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Semantics;

/// <summary>
/// Represents a rehearsal the model declares: a stage inside the production deployment, selected per request, with the preset it applies on top of production.
/// </summary>
/// <param name="Name">The name of the rehearsal, as the model declares it.</param>
/// <param name="Description">The description of the rehearsal, or <see langword="null"/> when the model gives none.</param>
/// <param name="Grants">The audiences the rehearsal grants, in ordinal order.</param>
/// <param name="Suspends">The parts the rehearsal suspends, as <c language="text">/</c>-separated module, feature and slice paths in ordinal order.</param>
public sealed record RealizedRehearsal(string Name, string? Description, ImmutableArray<string> Grants, ImmutableArray<string> Suspends);

/// <summary>
/// Represents the value a system setting has in one rehearsal.
/// </summary>
/// <remarks>
/// Exactly one of <paramref name="Value"/> and <paramref name="Secret"/> is set. A secret is named, never held: the deployment supplies its value.
/// </remarks>
/// <param name="Rehearsal">The rehearsal the value applies in.</param>
/// <param name="System">The system the setting belongs to.</param>
/// <param name="Setting">The name of the setting.</param>
/// <param name="Value">The literal value, or <see langword="null"/> when the setting is read from a secret.</param>
/// <param name="Secret">The name of the secret the value is read from, or <see langword="null"/> for a literal value.</param>
public sealed record RealizedRehearsalSetting(string Rehearsal, string System, string Setting, string? Value, string? Secret);

/// <summary>
/// Represents the rehearsals of an application and the system settings that have their own value in one of them.
/// </summary>
/// <remarks>
/// A rehearsal value overrides the production value at <c language="text">rehearsals:&lt;Name&gt;:&lt;key&gt;</c> and always falls back to it.
/// Without a rehearsal a request runs in production, and <c language="text">Production</c> and <c language="text">Main</c> are never rehearsal names.
/// </remarks>
/// <param name="Declarations">The declared rehearsals, in ordinal order of their names.</param>
/// <param name="Settings">The rehearsal values of system settings, in ordinal order of rehearsal, system and setting.</param>
public sealed partial record RealizedRehearsals(ImmutableArray<RealizedRehearsal> Declarations, ImmutableArray<RealizedRehearsalSetting> Settings)
{
    static readonly string[] _reserved = ["Production", "Main"];

    /// <summary>
    /// Gets the rehearsals of an application that declares none.
    /// </summary>
    public static RealizedRehearsals None { get; } = new([], []);

    /// <summary>
    /// Gets whether the application declares no rehearsal.
    /// </summary>
    public bool IsEmpty => Declarations.IsDefaultOrEmpty && Settings.IsDefaultOrEmpty;

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9-]{0,31}$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex RehearsalName { get; }

    /// <summary>
    /// Determines whether a name can name a rehearsal: a letter followed by at most 31 letters, digits or hyphens, and not a reserved name in any casing.
    /// </summary>
    /// <param name="name">The candidate name.</param>
    /// <returns><see langword="true"/> when the name is a valid rehearsal name.</returns>
    public static bool IsValidName(string? name) =>
        name is not null && RehearsalName.IsMatch(name) && !_reserved.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Derives the rehearsals of a semantic compilation.
    /// </summary>
    /// <remarks>
    /// This is the one place Stage reads rehearsals from Screenplay. Each <see cref="SemanticRehearsal"/> of ESM v74's
    /// <see cref="SemanticApplication.Rehearsals"/> becomes a <see cref="RealizedRehearsal"/>, and each setting of
    /// <see cref="SemanticCompilation.SystemConfigurations"/> that carries a <see cref="SemanticSystemSetting.Rehearsal"/> becomes a
    /// <see cref="RealizedRehearsalSetting"/>. A setting without a rehearsal is the production value and is not part of the rehearsals.
    /// </remarks>
    /// <param name="compilation">The <see cref="SemanticCompilation"/>.</param>
    /// <returns>The <see cref="RealizedRehearsals"/>; <see cref="None"/> when the model declares none.</returns>
    public static RealizedRehearsals From(SemanticCompilation compilation)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        var declarations = compilation.Model.Application.Rehearsals.IsDefault ? [] : compilation.Model.Application.Rehearsals;
        var configurations = compilation.SystemConfigurations.IsDefault ? [] : compilation.SystemConfigurations;
        return Create(
            declarations.Select(rehearsal => new RealizedRehearsal(
                rehearsal.Name,
                rehearsal.Description,
                rehearsal.Grants.IsDefault ? [] : rehearsal.Grants,
                rehearsal.Suspends.IsDefault ? [] : rehearsal.Suspends)),
            configurations.SelectMany(configuration => (configuration.Settings.IsDefault ? [] : configuration.Settings)
                .Select(setting => setting.Rehearsal is { } rehearsal
                    ? new RealizedRehearsalSetting(rehearsal, configuration.System, setting.Name, setting.Value, setting.Secret)
                    : null)
                .OfType<RealizedRehearsalSetting>()));
    }

    /// <summary>
    /// Creates the rehearsals in their canonical order, so two models that declare the same rehearsals in another order realize the same.
    /// </summary>
    /// <param name="declarations">The declared rehearsals.</param>
    /// <param name="settings">The rehearsal values of system settings.</param>
    /// <returns>The <see cref="RealizedRehearsals"/>; <see cref="None"/> when there are none.</returns>
    public static RealizedRehearsals Create(IEnumerable<RealizedRehearsal> declarations, IEnumerable<RealizedRehearsalSetting> settings)
    {
        var ordered = declarations
            .Select(rehearsal => rehearsal with
            {
                Grants = [.. rehearsal.Grants.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                Suspends = [.. rehearsal.Suspends.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]
            })
            .OrderBy(rehearsal => rehearsal.Name, StringComparer.Ordinal)
            .ToImmutableArray();
        var values = settings
            .OrderBy(setting => setting.Rehearsal, StringComparer.Ordinal)
            .ThenBy(setting => setting.System, StringComparer.Ordinal)
            .ThenBy(setting => setting.Setting, StringComparer.Ordinal)
            .ToImmutableArray();
        return ordered.IsEmpty && values.IsEmpty ? None : new(ordered, values);
    }

    /// <summary>
    /// Finds the declared rehearsal a name refers to, ignoring case as rehearsal names do.
    /// </summary>
    /// <param name="name">The name to look up.</param>
    /// <returns>The <see cref="RealizedRehearsal"/>, or <see langword="null"/> when none is declared by that name.</returns>
    public RealizedRehearsal? Find(string name) =>
        Declarations.IsDefault ? null : Declarations.FirstOrDefault(rehearsal => string.Equals(rehearsal.Name, name, StringComparison.OrdinalIgnoreCase));
}
