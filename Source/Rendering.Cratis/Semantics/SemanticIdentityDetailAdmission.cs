// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Claims;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Audits only the identity detail reads in declarative command event mappings.</summary>
internal static class SemanticIdentityDetailAdmission
{
    internal const string ErrorType = "IdentityDetailUnavailable";

    internal static EsmSupportStanding Known(EsmSupportStanding standing, ExecutableSemanticModel model)
    {
        if (!standing.UnknownMembers.Any(IsIdentityFinding)) return standing;
        var mappings = MappingPaths(model.Application).ToDictionary(mapping => mapping.Path, StringComparer.Ordinal);
        var seenRefusals = new HashSet<string>(StringComparer.Ordinal);
        var findings = ImmutableArray.CreateBuilder<SemanticUnknownMember>();
        foreach (var member in standing.UnknownMembers)
        {
            if (!IsIdentityFinding(member) || !mappings.TryGetValue(member.Path[..member.Path.LastIndexOf('.')], out var mapping) ||
                (member.Owner != mapping.Command.Id && member.Owner != mapping.Slice))
            {
                findings.Add(member);
                continue;
            }

            if (ClaimSource(model.Application, mapping.Detail) is null && seenRefusals.Add(mapping.Path))
            {
                findings.Add(member with
                {
                    Owner = mapping.Command.Id,
                    OwnerKind = "command",
                    Reason = UnsupportedSource(mapping.Command, mapping.Detail)
                });
            }
        }
        return standing with { UnknownMembers = findings.ToImmutable() };
    }

    internal static SemanticClaimIdentitySource? ClaimSource(SemanticApplication application, SemanticIdentityDetailExpression detail)
    {
        var declared = application.Identity?.Details.FirstOrDefault(candidate => string.Equals(candidate.Name, detail.Detail, StringComparison.Ordinal));
        return declared is { Source: SemanticClaimIdentitySource source } && declared.Type == detail.Type &&
            !string.Equals(source.Claim, ClaimTypes.Role, StringComparison.OrdinalIgnoreCase) ? source : null;
    }

    internal static string UnsupportedSource(SemanticCommand command, SemanticIdentityDetailExpression detail) =>
        $"Command '{command.Name}' cannot read identity detail '{detail.Detail}': only non-role claim sources are supported.";

    internal static bool Uses(SemanticCommand command) => command.Produces.Any(produced => Mappings(produced).Any());

    internal static IEnumerable<SemanticIdentityDetailExpression> Mappings(SemanticProducedEvent produced) =>
        produced.Mappings.Select(mapping => mapping.Source).OfType<SemanticIdentityDetailExpression>();

    internal static bool IsCommandRefusal(SemanticUnknownMember member) => member.Reason is not null && IsIdentityFinding(member);

    static bool IsIdentityFinding(SemanticUnknownMember member) =>
        member.OwnerKind != "esm" && member.Member switch
        {
            "SemanticExpressionKind.IdentityDetail" => member.Path.EndsWith(".Kind", StringComparison.Ordinal),
            "SemanticIdentityDetailExpression.Detail" => member.Path.EndsWith(".Detail", StringComparison.Ordinal),
            "SemanticIdentityDetailExpression.Type" => member.Path.EndsWith(".Type", StringComparison.Ordinal),
            _ => false
        };

    static IEnumerable<MappingPath> MappingPaths(SemanticApplication application) =>
        application.Modules.SelectMany((module, index) => InFeatures(module.Features, $"Application.Modules[{index}]"));

    static IEnumerable<MappingPath> InFeatures(ImmutableArray<SemanticFeature> features, string parent)
    {
        foreach (var (feature, index) in features.Select((feature, index) => (feature, index)))
        {
            var path = $"{parent}.Features[{index}]";
            foreach (var nested in InFeatures(feature.Features, path)) yield return nested;
            foreach (var (slice, position) in feature.Slices.Select((slice, position) => (slice, position)))
            {
                foreach (var mapping in InSlice(slice, $"{path}.Slices[{position}]")) yield return mapping;
            }
        }
    }

    static IEnumerable<MappingPath> InSlice(SemanticSlice slice, string parent)
    {
        foreach (var (command, index) in slice.Commands.Select((command, index) => (command, index)))
        {
            if (command.Handler is not null) continue;
            for (var production = 0; production < command.Produces.Length; production++)
            {
                var mappings = command.Produces[production].Mappings;
                for (var mapping = 0; mapping < mappings.Length; mapping++)
                {
                    if (mappings[mapping].Source is SemanticIdentityDetailExpression detail)
                    {
                        yield return new($"{parent}.Commands[{index}].Produces[{production}].Mappings[{mapping}].Source", slice.Id, command, detail);
                    }
                }
            }
        }
    }

    sealed record MappingPath(string Path, SemanticId Slice, SemanticCommand Command, SemanticIdentityDetailExpression Detail);
}
