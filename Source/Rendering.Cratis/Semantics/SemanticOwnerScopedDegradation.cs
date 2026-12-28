// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Qualifies owner-scoped render failures for graph-proven omission and describes each omitted owner.</summary>
/// <remarks>
/// An unsupported event member roots its event (STAGE-DEGRADE-001). A construct or slice that cannot be rendered roots its selected
/// constructs (STAGE-DEGRADE-002), because a slice artifact cannot be split.
/// </remarks>
internal static class SemanticOwnerScopedDegradation
{
    static readonly Dictionary<Type, string> _kinds = new()
    {
        [typeof(SemanticEventContract)] = "event",
        [typeof(SemanticCommand)] = "command",
        [typeof(SemanticReadModel)] = "readmodel",
        [typeof(SemanticProjection)] = "projection",
        [typeof(SemanticKeyedQuery)] = "query",
        [typeof(SemanticSpecification)] = "specification",
        [typeof(SemanticReaction)] = "reaction",
        [typeof(SemanticCapture)] = "capture",
        [typeof(SemanticSlice)] = "slice",
        [typeof(SemanticEventSource)] = "eventsource",
        [typeof(SemanticEventStream)] = "eventstream",
        [typeof(SemanticApplicationTrigger)] = "trigger",
        [typeof(SemanticConcept)] = "concept",
        [typeof(SemanticCompositeType)] = "type"
    };

    internal static IReadOnlyDictionary<SemanticId, string>? TryRoots(SemanticApplicationContext context, IEnumerable<ArtifactRenderDiagnostic> diagnostics, SemanticDependencyIndex index, Settings settings)
    {
        if (settings.Strict) return null;
        var errors = diagnostics.Where(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error).ToArray();
        var owned = errors.Where(context.OwnerScopedRefusals.Contains).ToArray();
        if (!EligibleErrors(context, errors, owned) || RootsOf(context, owned) is not { } roots) return null;
        var omission = SemanticOwnerOmission.Compute(context, index, roots);
        return EligibleClosure(context, omission, settings) ? roots : null;
    }

    internal static (ImmutableArray<ArtifactRenderDiagnostic> Warnings, ImmutableArray<ArtifactRenderDegradation> Degradations,
        ImmutableArray<ArtifactRenderRefusal> Refusals) Evidence(SemanticApplicationContext context, SemanticOwnerOmission omission)
    {
        var owners = Owners(context);
        var inventory = CratisSelectedSemanticOwners.Enumerate(context).Select(owner => owner.Id).ToHashSet();
        var warnings = ImmutableArray.CreateBuilder<ArtifactRenderDiagnostic>();
        var degradations = ImmutableArray.CreateBuilder<ArtifactRenderDegradation>();
        var refusals = ImmutableArray.CreateBuilder<ArtifactRenderRefusal>();
        foreach (var identity in omission.OrderedClosure.OrderBy(owner => omission.Roots.ContainsKey(owner) ? 0 : 1))
        {
            var (kind, name) = owners[identity];
            var description = Describe(context, omission, identity, (kind, name));
            refusals.Add(new(identity, kind, [description.Code]));
            if (!inventory.Contains(identity)) continue;
            var warning = new ArtifactRenderDiagnostic(description.Code, ArtifactRenderDiagnosticSeverity.Warning, description.Message, identity);
            warnings.Add(warning);
            degradations.Add(new(warning, description.Remedy));
        }
        return (warnings.ToImmutable(), degradations.ToImmutable(), refusals.ToImmutable());
    }

    internal static IEnumerable<SemanticId> SliceConstructs(SemanticSlice slice) =>
        slice.Commands.Select(command => command.Id).Concat(slice.Events.Select(@event => @event.Id)).Concat(slice.ReadModels.Select(model => model.Id))
            .Concat(slice.Projections.Select(projection => projection.Id)).Concat(slice.Queries.Select(query => query.Id))
            .Concat(slice.Reactions.Select(reaction => reaction.Id)).Concat(slice.Captures.Select(capture => capture.Id))
            .Concat(slice.Specifications.Select(specification => specification.Id));

    static bool EligibleErrors(SemanticApplicationContext context, ArtifactRenderDiagnostic[] errors, ArtifactRenderDiagnostic[] owned)
    {
        if (owned.Length == 0) return false;
        var otherErrors = errors.Except(owned).ToArray();
        return otherErrors.Length == 0 || !SemanticRefusalScope.Classify(context, otherErrors).IsEmpty;
    }

    static Dictionary<SemanticId, string>? RootsOf(SemanticApplicationContext context, ArtifactRenderDiagnostic[] owned)
    {
        var selected = CratisSelectedSemanticOwners.Enumerate(context).Select(owner => owner.Id).ToHashSet();
        var roots = new SortedDictionary<SemanticId, string>(Comparer<SemanticId>.Create((left, right) => string.CompareOrdinal(left.ToString(), right.ToString())));

        // An event member root wins over a construct root on the same owner, so its original cause stays visible.
        foreach (var diagnostic in owned.OrderBy(diagnostic => IsEventMemberFailure(context, diagnostic) ? 0 : 1))
        {
            var members = RootMembers(context, diagnostic, selected);
            if (members.Count == 0) return null;
            foreach (var member in members) roots.TryAdd(member, IsEventMemberFailure(context, diagnostic) ? ArtifactRenderDegradationCodes.UnknownOwnerMember : ArtifactRenderDegradationCodes.UnsupportedConstruct);
        }
        return roots.ToDictionary();
    }

    static IReadOnlyList<SemanticId> RootMembers(SemanticApplicationContext context, ArtifactRenderDiagnostic diagnostic, HashSet<SemanticId> selected)
    {
        if (IsEventMemberFailure(context, diagnostic) || selected.Contains(diagnostic.Artifact)) return [diagnostic.Artifact];
        return SliceOf(context, diagnostic.Artifact) is { } slice ? [.. SliceConstructs(slice).Where(selected.Contains)] : [];
    }

    static bool IsEventMemberFailure(SemanticApplicationContext context, ArtifactRenderDiagnostic diagnostic) =>
        diagnostic.Code == "STAGE-ESM-012" && context.Events.ContainsKey(diagnostic.Artifact);

    static SemanticSlice? SliceOf(SemanticApplicationContext context, SemanticId identity) =>
        context.AllSlices.Select(located => located.Slice).FirstOrDefault(slice => slice.Id == identity);

    // The failure that roots an owner: its own owner-scoped refusal, or the refusal of the slice that renders it.
    static ArtifactRenderDiagnostic RootCause(SemanticApplicationContext context, SemanticId identity) =>
        context.OwnerScopedRefusals.FirstOrDefault(diagnostic => diagnostic.Artifact == identity && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error)
            ?? context.OwnerScopedRefusals.First(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error &&
                SliceOf(context, diagnostic.Artifact) is { } slice && SliceConstructs(slice).Contains(identity));

    static bool EligibleClosure(SemanticApplicationContext context, SemanticOwnerOmission? omission, Settings settings)
    {
        if (omission is null) return false;
        if (settings.Removals is { Count: > 0 } && omission.OrderedClosure.Any(context.ReadModels.ContainsKey)) return false;
        var owners = Owners(context);
        return omission.OrderedClosure.All(owners.ContainsKey);
    }

    static (string Code, string Message, string Remedy) Describe(SemanticApplicationContext context, SemanticOwnerOmission omission, SemanticId identity, (string Kind, string Name) owner)
    {
        if (omission.Roots.TryGetValue(identity, out var code) && code == ArtifactRenderDegradationCodes.UnsupportedConstruct)
        {
            var cause = RootCause(context, identity);
            var scope = cause.Artifact == identity ? string.Empty : " because its slice cannot be rendered";
            return (code, $"Omitted {owner.Kind} '{owner.Name}'{scope} ({cause.Code}): {cause.Message}",
                "Change the modeled construct or its implementation so this Stage version can render it, or upgrade Stage to a version that does.");
        }
        if (omission.Roots.ContainsKey(identity))
        {
            var original = context.OwnerScopedRefusals.First(diagnostic => diagnostic.Artifact == identity).Message;
            return ("STAGE-DEGRADE-001", $"Omitted event '{owner.Name}' (STAGE-ESM-012): {original}",
                "Upgrade Stage to a version that supports this member, or change the event member to a supported type.");
        }
        var roots = string.Join(", ", omission.Causes[identity]);
        return ("STAGE-DEGRADE-005", $"Omitted {owner.Kind} '{owner.Name}' because it depends on an omitted owner. Caused by: {roots}",
            $"Resolve the root cause on {roots}.");
    }

    static Dictionary<SemanticId, (string Kind, string Name)> Owners(SemanticApplicationContext context)
    {
        var declarations = context.Concepts.Values.Cast<object>().Concat(context.Types.Values)
            .Concat(context.Application.EventSources).Concat(context.Application.EventSources.SelectMany(source => source.Streams))
            .Concat(context.Application.Triggers).Concat(context.AllSlices.SelectMany(located => InSlice(located.Slice)));
        return declarations.ToDictionary(owner => (SemanticId)owner.GetType().GetProperty("Id")!.GetValue(owner)!, owner => (_kinds[owner.GetType()], (string)owner.GetType().GetProperty("Name")!.GetValue(owner)!));
    }

    static IEnumerable<object> InSlice(SemanticSlice slice) => new object[] { slice }.Concat(slice.Commands).Concat(slice.Events)
        .Concat(slice.ReadModels).Concat(slice.Projections).Concat(slice.Queries).Concat(slice.Specifications).Concat(slice.Reactions).Concat(slice.Captures);

    internal sealed record Settings(bool Strict, IReadOnlyList<ArtifactRemoval>? Removals = null);
}
