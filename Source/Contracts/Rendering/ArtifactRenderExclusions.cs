// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Rendering;

static class ArtifactRenderExclusions
{
    internal const string Remedy = "Correct the listed Screenplay diagnostics, then recompile and re-render the model.";

    internal static ImmutableArray<SemanticExclusion> Normalize(ArtifactRenderRequest request)
    {
        if (request.Exclusions.IsDefault) throw new InvalidArtifactRenderContract("Semantic exclusions must be initialized.");
        if (request.Exclusions.IsEmpty) return [];
        foreach (var exclusion in request.Exclusions) Validate(exclusion, request.Model.Application);
        if (request.Exclusions.Select(exclusion => (exclusion.Kind, exclusion.Address)).Distinct().Count() != request.Exclusions.Length)
            throw new InvalidArtifactRenderContract("Semantic exclusions contain a duplicate kind and address.");
        return [.. request.Exclusions.OrderBy(exclusion => exclusion.Kind.ToString(), StringComparer.Ordinal)
            .ThenBy(exclusion => exclusion.Address, StringComparer.Ordinal).Select(Normalize)];
    }

    internal static SemanticId Parent(SemanticExclusion exclusion, SemanticApplication application) =>
        exclusion.ParentId is { IsSet: true } parent ? parent : application.Id;

    internal static ImmutableArray<ArtifactRenderDegradation> Evidence(ImmutableArray<SemanticExclusion> exclusions, SemanticApplication application) =>
        [.. exclusions.Where(exclusion => !IsDependent(exclusion)).Concat(exclusions.Where(IsDependent)).Select(exclusion => new ArtifactRenderDegradation(
            new(
                ArtifactRenderDegradationCodes.UnsupportedConstruct,
                ArtifactRenderDiagnosticSeverity.Warning,
                Message(exclusion, exclusions),
                Parent(exclusion, application)),
            Remedy))];

    /// <summary>
    /// Describes why an exclusion happened on one line: a root names its first diagnostic and source location, a dependent names the root exclusions it ultimately depends on and their codes.
    /// </summary>
    /// <param name="exclusion">The normalized exclusion.</param>
    /// <param name="exclusions">Every normalized exclusion of the render, used to find the roots of a dependent.</param>
    /// <returns>The single-line warning message.</returns>
    internal static string Message(SemanticExclusion exclusion, ImmutableArray<SemanticExclusion> exclusions)
    {
        if (IsDependent(exclusion))
        {
            var roots = Roots(exclusion, exclusions);
            return SingleLine($"{exclusion.Kind} '{exclusion.Address}' excluded from the executable model because it depends on {string.Join(", ", roots.Select(Describe))}.");
        }

        var codes = string.Join(", ", exclusion.Diagnostics.Select(diagnostic => diagnostic.Code).Distinct().Order(StringComparer.Ordinal));
        var first = exclusion.Diagnostics[0];
        var more = exclusion.Diagnostics.Length - 1;
        var others = more == 0 ? string.Empty : $" (+{more.ToString(CultureInfo.InvariantCulture)} more in UNSUPPORTED.md)";
        return SingleLine($"{exclusion.Kind} '{exclusion.Address}' excluded from the executable model ({codes}): {first.Code}: {first.Message} at {Location(first.Location)}{others}.");
    }

    internal static string Digest(string original, ImmutableArray<SemanticExclusion> exclusions)
    {
        if (exclusions.IsEmpty) return original;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, new UTF8Encoding(false), leaveOpen: true);
        writer.Write("stage-render-semantic-exclusions/v1");
        writer.Write(original);
        writer.Write(JsonSerializer.Serialize(exclusions));
        writer.Flush();
        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }

    static bool IsDependent(SemanticExclusion exclusion) => exclusion.Cause == SemanticExclusionCause.Dependent && !exclusion.DependsOn.IsEmpty;

    static string Describe((SemanticExclusionKind Kind, string Address, string Codes) root) =>
        root.Codes.Length == 0 ? $"{root.Kind} '{root.Address}'" : $"{root.Kind} '{root.Address}' ({root.Codes})";

    // Follows dependents to the exclusions that are not themselves waiting on another exclusion; a dependency outside the set is named as it is.
    static List<(SemanticExclusionKind Kind, string Address, string Codes)> Roots(SemanticExclusion exclusion, ImmutableArray<SemanticExclusion> exclusions)
    {
        var roots = new List<(SemanticExclusionKind, string, string)>();
        var visited = new HashSet<(SemanticExclusionKind, string)> { (exclusion.Kind, exclusion.Address) };
        var pending = new Queue<SemanticExclusionReference>(exclusion.DependsOn);
        while (pending.Count > 0)
        {
            var dependency = pending.Dequeue();
            if (!visited.Add((dependency.Kind, dependency.Address))) continue;
            var target = exclusions.FirstOrDefault(candidate => candidate.Kind == dependency.Kind && candidate.Address == dependency.Address);
            if (target is not null && IsDependent(target))
            {
                foreach (var next in target.DependsOn) pending.Enqueue(next);
                continue;
            }

            var codes = target is null ? string.Empty : string.Join(", ", target.Diagnostics.Select(diagnostic => diagnostic.Code).Distinct().Order(StringComparer.Ordinal));
            roots.Add((dependency.Kind, dependency.Address, codes));
        }

        return [.. roots.OrderBy(root => root.Item1.ToString(), StringComparer.Ordinal).ThenBy(root => root.Item2, StringComparer.Ordinal)];
    }

    static string Location(SourceLocation location) =>
        $"{(string.IsNullOrWhiteSpace(location.Path) ? "source unavailable" : location.Path)}:{location.Line.ToString(CultureInfo.InvariantCulture)}:{location.Column.ToString(CultureInfo.InvariantCulture)}";

    static string SingleLine(string text) => new([.. text.Select(character => char.IsControl(character) || character is '\u2028' or '\u2029' ? ' ' : character)]);

    static void Validate(SemanticExclusion exclusion, SemanticApplication application)
    {
        if (exclusion is null || !HasAddress(exclusion) || !HasMetadata(exclusion))
            throw new InvalidArtifactRenderContract("A semantic exclusion requires a kind, address, initialized diagnostics and dependencies.");
        if (exclusion.Diagnostics.Any(InvalidDiagnostic))
            throw new InvalidArtifactRenderContract("A semantic exclusion requires usable compiler diagnostics.");
        if (exclusion.DependsOn.Any(InvalidDependency))
            throw new InvalidArtifactRenderContract("A semantic exclusion requires usable dependency references.");
        if (!Parents(application).Contains(Parent(exclusion, application)))
            throw new InvalidArtifactRenderContract("A semantic exclusion parent must be a retained application, module, or feature.");
    }

    static bool HasAddress(SemanticExclusion exclusion) => Enum.IsDefined(exclusion.Kind) && !string.IsNullOrWhiteSpace(exclusion.Address);

    static bool HasMetadata(SemanticExclusion exclusion) => !exclusion.Diagnostics.IsDefaultOrEmpty && !exclusion.DependsOn.IsDefault && Enum.IsDefined(exclusion.Cause);

    static bool InvalidDiagnostic(Diagnostic diagnostic) =>
        diagnostic is null || string.IsNullOrWhiteSpace(diagnostic.Code) || string.IsNullOrWhiteSpace(diagnostic.Message);

    static bool InvalidDependency(SemanticExclusionReference dependency) =>
        dependency is null || !Enum.IsDefined(dependency.Kind) || string.IsNullOrWhiteSpace(dependency.Address);

    static IEnumerable<SemanticId> Parents(SemanticApplication application) =>
        new[] { application.Id }.Concat(application.Modules.SelectMany(module => new[] { module.Id }.Concat(module.Features.SelectMany(FeatureParents))));

    static IEnumerable<SemanticId> FeatureParents(SemanticFeature feature) =>
        new[] { feature.Id }.Concat(feature.Features.SelectMany(FeatureParents));

    static SemanticExclusion Normalize(SemanticExclusion exclusion) => exclusion with
    {
        ParentId = exclusion.ParentId is { IsSet: true } parent ? parent : null,
        Diagnostics = [.. exclusion.Diagnostics.OrderBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
            .ThenBy(diagnostic => diagnostic.Message, StringComparer.Ordinal)
            .ThenBy(diagnostic => JsonSerializer.Serialize(diagnostic), StringComparer.Ordinal)],
        DependsOn = [.. exclusion.DependsOn.OrderBy(dependency => dependency.Kind.ToString(), StringComparer.Ordinal)
            .ThenBy(dependency => dependency.Address, StringComparer.Ordinal)]
    };
}
