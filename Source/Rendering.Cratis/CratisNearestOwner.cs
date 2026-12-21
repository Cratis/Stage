// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis;

static class CratisNearestOwner
{
    internal static (SemanticId Id, ArtifactRenderConstructKind Kind) Resolve(SemanticApplicationContext context, SemanticId artifact)
    {
        var owner = CratisSelectedSemanticOwners.Enumerate(context).FirstOrDefault(owner => owner.Id == artifact);
        return owner.Id.IsSet ? owner : ResolveScope(context, artifact);
    }

    internal static (SemanticId Id, ArtifactRenderConstructKind Kind) ResolveScope(SemanticApplicationContext context, SemanticId artifact)
    {
        var located = context.SelectedSlices().FirstOrDefault(slice => slice.Slice.Id == artifact || slice.Declares(artifact));
        if (located is not null) return (located.Feature.Id, ArtifactRenderConstructKind.Feature);

        var application = context.Application;
        if (Features(application).Any(feature => feature.Id == artifact)) return (artifact, ArtifactRenderConstructKind.Feature);
        if (application.Modules.Any(module => module.Id == artifact)) return (artifact, ArtifactRenderConstructKind.Module);
        return (application.Id, ArtifactRenderConstructKind.Application);
    }

    internal static IEnumerable<SemanticAddress> ScopeAddresses(SemanticApplication application, ApplicationIdentity identity, SemanticId id, ArtifactRenderConstructKind kind) =>
        kind switch
        {
            ArtifactRenderConstructKind.Application => [SemanticAddress.ForApplication(identity)],
            ArtifactRenderConstructKind.Module => application.Modules.Where(module => module.Id == id).Select(module => SemanticAddress.ForModule(identity, module.Name)),
            ArtifactRenderConstructKind.Feature => FeatureAddresses(application, identity, id),
            _ => []
        };

    static IEnumerable<SemanticAddress> FeatureAddresses(SemanticApplication application, ApplicationIdentity identity, SemanticId id) =>
        Features(application).Where(feature => feature.Id == id).Select(feature => SemanticAddress.ForFeature(identity, feature.Module, feature.Path));

    static IEnumerable<(SemanticId Id, string Module, ImmutableArray<string> Path)> Features(SemanticApplication application) =>
        application.Modules.SelectMany(module => module.Features.SelectMany(feature => Features(module.Name, feature, [feature.Name])));

    static IEnumerable<(SemanticId Id, string Module, ImmutableArray<string> Path)> Features(string module, SemanticFeature feature, ImmutableArray<string> path) =>
        feature.Features.SelectMany(child => Features(module, child, path.Add(child.Name))).Prepend((feature.Id, module, path));
}
