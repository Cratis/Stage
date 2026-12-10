// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Syntax;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static class ExcludedReadModelsInput
{
    internal const string Name = "cratis-authoring:excluded-read-models";
    const string Version = "1";

    internal static ArtifactRenderProfile With(ArtifactRenderProfile profile, SemanticCompilation compilation)
    {
        var inputs = profile.Inputs.Where(input => input.Name != Name).ToImmutableArray();
        var owners = FindOwners(profile, compilation);
        if (owners.Length > 0) inputs = inputs.Add(Encode(new(compilation.Model.Revision.ToString(), owners)));
        return inputs.SequenceEqual(profile.Inputs) ? profile :
            ArtifactRenderProfile.Create(profile.Target, profile.TargetVersion, profile.Renderer, profile.RendererVersion, inputs);
    }

    internal static bool IsValid(ArtifactRenderProfile profile, ExecutableSemanticModel? model) => TryRead(profile, model, out _);

    internal static HashSet<SemanticId> Matching(ArtifactRenderRequest request)
    {
        if (request.Exclusions.IsDefaultOrEmpty) return [];
        var excluded = ExcludedSliceMembers.Slices(request.Exclusions);
        if (excluded.Count == 0 || !TryRead(request.Profile, request.Model, out var owners)) return [];
        return [.. owners.Where(owner => excluded.Contains((owner.Address, SemanticId.Parse(owner.ParentId))))
            .Select(owner => SemanticId.Parse(owner.ReadModel))];
    }

    static Owner[] FindOwners(ArtifactRenderProfile profile, SemanticCompilation compilation)
    {
        if (!ReducerConventionInput.TryRead(profile, compilation.Model.Application.Name, out var convention) || convention.Overrides.IsEmpty) return [];

        HashSet<SemanticId> missing = [.. convention.Overrides.Keys.Except(compilation.SourceMap.Entries.Select(entry => entry.SemanticId))];
        if (missing.Count == 0 || ReadSource(compilation) is not { } source) return [];

        var catalog = compilation.Documents.IdentityCatalog;
        return [.. source.Modules.SelectMany(module => module.Features.SelectMany(feature => Owners(catalog, module.Name, feature, [feature.Name])))
            .Where(owner => missing.Contains(SemanticId.Parse(owner.ReadModel)))
            .Distinct().OrderBy(owner => owner.ReadModel, StringComparer.Ordinal)];
    }

    static ApplicationSyntax? ReadSource(SemanticCompilation compilation)
    {
        try
        {
            return ApplicationRealization.ReadSyntax(compilation);
        }
        catch (ArgumentException)
        {
            // Without source ownership the override still goes through normal admission.
            return null;
        }
    }

    static IEnumerable<Owner> Owners(SemanticIdentityCatalog catalog, string module, FeatureSyntax feature, ImmutableArray<string> path)
    {
        var parent = catalog.ResolveSemantic(SemanticAddress.ForFeature(catalog.Application, module, path));
        foreach (var slice in feature.Slices)
        {
            var address = SemanticAddress.ForSlice(catalog.Application, module, path, slice.Name);
            var slicePath = string.Join('/', [module, .. path, slice.Name]);
            foreach (var model in slice.ReadModels ?? [])
            {
                yield return new(catalog.ResolveSemantic(SemanticAddress.ForReadModel(address, model.Name)).ToString(), slicePath, parent.ToString());
            }
        }

        foreach (var owner in feature.Features.SelectMany(child => Owners(catalog, module, child, path.Add(child.Name))))
        {
            yield return owner;
        }
    }

    static bool TryRead(ArtifactRenderProfile profile, ExecutableSemanticModel? model, out Owner[] owners)
    {
        owners = [];
        var inputs = profile.Inputs.Where(input => input.Name == Name).ToArray();
        if (inputs.Length == 0) return true;
        if (inputs.Length != 1 || inputs[0].Version != Version) return false;
        try
        {
            var input = inputs[0];
            var candidate = JsonSerializer.Deserialize<Catalog>(input.Bytes.AsSpan());
            if (!IsCanonical(candidate, input, model)) return false;
            owners = candidate!.Owners;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    static bool IsCanonical(Catalog? candidate, ArtifactRenderInput input, ExecutableSemanticModel? model)
    {
        if (candidate?.Owners is not { Length: > 0 }) return false;
        if (!MatchesModel(candidate.ModelRevision, model)) return false;
        if (!candidate.Owners.All(IsValidOwner)) return false;

        var ids = candidate.Owners.Select(owner => owner.ReadModel).ToArray();
        return ids.SequenceEqual(ids.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal), StringComparer.Ordinal) &&
            input.Bytes.SequenceEqual(Encode(candidate).Bytes);
    }

    static bool MatchesModel(string revision, ExecutableSemanticModel? model) =>
        !string.IsNullOrWhiteSpace(revision) && (model is null || revision == model.Revision.ToString());

    static bool IsValidOwner(Owner? owner) =>
        owner is { Address.Length: > 0 } && SemanticId.TryParse(owner.ReadModel, out _) && SemanticId.TryParse(owner.ParentId, out _);

    static ArtifactRenderInput Encode(Catalog catalog) => ArtifactRenderInput.Create(Name, Version, [.. JsonSerializer.SerializeToUtf8Bytes(catalog)]);

    sealed record Catalog(string ModelRevision, Owner[] Owners);

    sealed record Owner(string ReadModel, string Address, string ParentId);
}
