// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis;

static class CratisSemanticInventory
{
    // Codes whose omission the dependency graph proves; their owners are reported as omitted leaves, not refusals.
    static readonly ImmutableHashSet<string> _graphProvenCodes = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        ArtifactRenderDegradationCodes.UnknownOwnerMember,
        ArtifactRenderDegradationCodes.DependencyDegradation);

    internal static ArtifactRenderInventory Create(
        ArtifactRenderRequest request,
        ArtifactRenderPlan plan,
        CratisRenderingOptions options,
        IReadOnlyDictionary<SemanticId, ImmutableArray<SemanticId>>? omissionCauses = null)
    {
        var context = new SemanticApplicationContext(request, options);
        var owners = CratisSelectedSemanticOwners.Enumerate(context).Distinct().ToArray();
        var assignments = Assignments(context, plan.CanPublishArtifacts);
        var deniedCommands = context.Commands.Values.Where(SemanticDeniedValidations.Denies).Select(command => command.Id).ToHashSet();
        var constructs = owners.Select(owner => Construct(owner.Id, owner.Kind, Address(request, assignments, owner.Id), plan, omissionCauses, deniedCommands));
        return ArtifactRenderInventory.Create(plan.CanPublishArtifacts
            ? [.. constructs]
            : ContainRefusals(context, plan, assignments, constructs.ToDictionary(construct => construct.Identity)));
    }

    static Dictionary<SemanticId, SemanticIdentityAssignment[]> Assignments(SemanticApplicationContext context, bool canPublish)
    {
        var request = context.Request;
        var identities = request.SemanticIdentities;
        if (canPublish) return Index(identities.Concat(CratisBootstrapLocations.Resolve(context, request)));

        // A refused declaration may no longer match the name used in the catalog. Prefer retained identities.
        identities = (identities.IsDefault ? [] : identities).AddRange(request.IdentityCatalog?.Semantics ?? []);
        var retained = identities.Select(assignment => assignment.Id).ToHashSet();
        return Index(identities.Concat(CratisBootstrapLocations.Resolve(context, request, retained)));
    }

    static Dictionary<SemanticId, SemanticIdentityAssignment[]> Index(IEnumerable<SemanticIdentityAssignment> assignments) =>
        assignments.GroupBy(assignment => assignment.Id).ToDictionary(group => group.Key, group => group.ToArray());

    static ImmutableArray<ArtifactRenderConstruct> ContainRefusals(
        SemanticApplicationContext context,
        ArtifactRenderPlan plan,
        Dictionary<SemanticId, SemanticIdentityAssignment[]> assignments,
        Dictionary<SemanticId, ArtifactRenderConstruct> constructs)
    {
        // Strict acceptance can promote warnings; only original generation errors are refusal reasons.
        var diagnostics = plan.Strict ? plan.WithAcceptance(plan.Degradations).Diagnostics : plan.Diagnostics;
        var groups = diagnostics.Where(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && !CratisSafetyCodes.All.Contains(diagnostic.Code))
            .GroupBy(diagnostic => RefusalOwner(context, constructs, diagnostic.Artifact));
        foreach (var group in groups)
        {
            var (id, kind) = group.Key;
            var construct = constructs.GetValueOrDefault(id) ?? new(id, kind, null, ArtifactRenderOutcome.Refused)
            {
                SemanticLocator = assignments.ContainsKey(id)
                    ? Address(context.Request, assignments, id)
                    : CratisBootstrapLocations.ResolveScope(context, id, kind)
            };
            constructs[id] = construct with { Outcome = ArtifactRenderOutcome.Refused, RefusalReasons = [.. group] };
        }
        return [.. constructs.Values];
    }

    static (SemanticId Id, ArtifactRenderConstructKind Kind) RefusalOwner(
        SemanticApplicationContext context,
        Dictionary<SemanticId, ArtifactRenderConstruct> constructs,
        SemanticId artifact)
    {
        var owner = CratisNearestOwner.Resolve(context, artifact);
        return constructs.TryGetValue(owner.Id, out var construct) && construct.Outcome != ArtifactRenderOutcome.Rendered
            ? CratisNearestOwner.ResolveScope(context, artifact)
            : owner;
    }

    static SemanticAddress Address(ArtifactRenderRequest request, Dictionary<SemanticId, SemanticIdentityAssignment[]> assignments, SemanticId identity)
    {
        var addresses = new List<SemanticAddress>();
        if (assignments.TryGetValue(identity, out var candidates))
        {
            addresses.AddRange(candidates.Select(assignment => assignment.Address));
        }
        addresses.AddRange(request.ImplementationRequirements.Where(requirement => requirement.Source.SemanticId == identity).Select(requirement => requirement.Owner));
        var distinct = addresses.Distinct().ToArray();
        if (distinct.Length != 1)
        {
            throw new InvalidArtifactRenderContract("A selected semantic owner requires one consistent retained catalog or native implementation-owner address.");
        }
        return distinct[0];
    }

    static ArtifactRenderConstruct Omitted(ArtifactRenderPlan plan, ArtifactRenderConstructKind kind, SemanticAddress address, ArtifactRenderRefusal omission) =>
        new(omission.Artifact, kind, null, ArtifactRenderOutcome.Refused)
        {
            SemanticLocator = address,
            RefusalReasons = [.. plan.Diagnostics.Where(diagnostic => diagnostic.Artifact == omission.Artifact && omission.Codes.Contains(diagnostic.Code))]
        };

    static ArtifactRenderConstruct Construct(
        SemanticId identity,
        ArtifactRenderConstructKind kind,
        SemanticAddress address,
        ArtifactRenderPlan plan,
        IReadOnlyDictionary<SemanticId, ImmutableArray<SemanticId>>? omissionCauses,
        HashSet<SemanticId> deniedCommands)
    {
        var omission = plan.Refusals.SingleOrDefault(refusal => refusal.Artifact == identity);
        var evidence = plan.Degradations.Where(gap => gap.Diagnostic.Artifact == identity).ToArray();
        if (omission is not null && !IsGraphProvenOmission(omission, evidence, omissionCauses)) return Omitted(plan, kind, address, omission);
        var placeholder = kind == ArtifactRenderConstructKind.ReadModel ? ArtifactRenderPlaceholderKind.RetainedSignatureOrType : ArtifactRenderPlaceholderKind.ThrowingOperationBody;
        if (kind == ArtifactRenderConstructKind.Command && deniedCommands.Contains(identity))
        {
            placeholder = ArtifactRenderPlaceholderKind.DenyEnclosingOperation;
        }
        if (omission is not null)
        {
            placeholder = ArtifactRenderPlaceholderKind.GraphProvenOmittedLeaf;
        }
        return new(identity, kind, null, evidence.Length == 0 ? ArtifactRenderOutcome.Rendered : ArtifactRenderOutcome.Degraded)
        {
            SemanticLocator = address,
            Degradations = [.. evidence.Select(gap => new ArtifactRenderConstructGap(gap, placeholder, gap.Diagnostic.Message, null)
            {
                SemanticLocator = address,
                Roots = Roots(gap, plan.Degradations, omissionCauses)
            })]
        };
    }

    // An unsupported construct is also reported for unrelated warnings, so it proves an omission only for an owner in the omission closure.
    static bool IsGraphProvenOmission(
        ArtifactRenderRefusal omission,
        ArtifactRenderDegradation[] evidence,
        IReadOnlyDictionary<SemanticId, ImmutableArray<SemanticId>>? omissionCauses) =>
        (omission.Codes.Any(_graphProvenCodes.Contains) ||
            (omission.Codes.Contains(ArtifactRenderDegradationCodes.UnsupportedConstruct) && omissionCauses?.ContainsKey(omission.Artifact) == true)) &&
        omission.Codes.All(code => evidence.Any(gap => gap.Diagnostic.Code == code));

    static ImmutableArray<ArtifactRenderGapReference> Roots(
        ArtifactRenderDegradation gap,
        ImmutableArray<ArtifactRenderDegradation> evidence,
        IReadOnlyDictionary<SemanticId, ImmutableArray<SemanticId>>? omissionCauses)
    {
        if (gap.Diagnostic.Code != ArtifactRenderDegradationCodes.DependencyDegradation ||
            omissionCauses is null || !omissionCauses.TryGetValue(gap.Diagnostic.Artifact, out var roots))
        {
            return [];
        }
        return [.. evidence.Where(root => roots.Contains(root.Diagnostic.Artifact) && root.Diagnostic.Code != ArtifactRenderDegradationCodes.DependencyDegradation)
            .Select(root => new ArtifactRenderGapReference(root.Diagnostic.Artifact, root.Diagnostic.Code)).Distinct()
            .OrderBy(root => root.Owner.ToString(), StringComparer.Ordinal).ThenBy(root => root.Code, StringComparer.Ordinal)];
    }
}
