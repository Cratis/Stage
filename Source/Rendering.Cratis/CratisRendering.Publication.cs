// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.Stage.Rendering.Cratis;

public static partial class CratisRendering
{
    static readonly string[] _aggregatePolicyPaths = ["GeneratedPolicies/Policies.cs", "GeneratedPolicies/PolicyBodies.cs", "TypedContexts/PolicyContext.cs"];

    /// <summary>
    /// Checks stored event identities and shared layouts before the publisher writes any artifacts.
    /// Every scope preserves event identities; scoped plans require application scope over an aggregate policy layout or to update localization catalogs.
    /// </summary>
    /// <param name="plan">The destination-independent plan, including its requested scope and artifact placement.</param>
    /// <param name="readExistingFile">
    /// Reads an application-root-relative path. Return null only when the file is confirmed absent; let any read failure
    /// throw, so the check fails closed instead of treating an unreadable destination file as absent.
    /// </param>
    /// <returns>A compatible result, refused event identity changes, the paths requiring application scope, or unsafe removals.</returns>
    /// <remarks>
    /// Identical content is compatible. Otherwise, declaration syntax distinguishes the split layout from aggregate
    /// policy classes, per-site bodies and typed wrappers. Unrecognized content requires application scope.
    /// Every required removal must match its expected hash or already be absent, and no migrated read model may keep its previous
    /// classic reducer file without a removal; both checks run at every scope.
    /// This check does not replace the publisher's ownership, concurrency, recovery or write-failure checks.
    /// </remarks>
    public static CratisPublicationCheck CheckPublication(ArtifactRenderPlan plan, Func<string, string?> readExistingFile)
    {
        if (plan.Scope.Kind != ArtifactRenderScopeKind.Application)
        {
            var requiresApplication = CheckPolicyLayout(plan, readExistingFile) ?? CheckLocalizationLayout(plan, readExistingFile);
            if (requiresApplication is not null) return requiresApplication;
        }

        if (CheckEventTypeIds(plan, readExistingFile) is { } eventChanges)
        {
            return eventChanges;
        }

        return CheckRemovals(plan, readExistingFile) is { } unsafeRemovals
            ? unsafeRemovals
            : new CratisPublicationCheck.Compatible();
    }

    static CratisPublicationCheck.RequiresApplicationScope? CheckPolicyLayout(ArtifactRenderPlan plan, Func<string, string?> readExistingFile)
    {
        var paths = plan.Artifacts.Where(artifact => AggregatePolicyPath(artifact.RelativePath) is not null)
            .Where(artifact => readExistingFile(artifact.RelativePath) is { } existing &&
                NormalizeLineEndings(existing) != Encoding.UTF8.GetString(artifact.Bytes.AsSpan()) &&
                !IsSplitPolicyLayout(AggregatePolicyPath(artifact.RelativePath)!, existing))
            .Select(artifact => artifact.RelativePath).ToImmutableArray();

        return paths.IsEmpty
            ? null
            : new CratisPublicationCheck.RequiresApplicationScope(
                paths,
                "The destination contains an aggregate or unrecognized policy layout. Render the entire application before publishing a scoped plan so unselected operations retain their policies.");
    }

    static CratisPublicationCheck.RequiresApplicationScope? CheckLocalizationLayout(ArtifactRenderPlan plan, Func<string, string?> readExistingFile)
    {
        var catalogs = plan.Artifacts.Where(artifact => IsLocalizationPath(artifact.RelativePath))
            .ToDictionary(artifact => artifact.RelativePath, StringComparer.Ordinal);
        var paths = catalogs.Values.Where(artifact => readExistingFile(artifact.RelativePath) is not { } existing ||
                NormalizeLineEndings(existing) != Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))
            .Select(artifact => artifact.RelativePath)
            .Concat(plan.PublicationWatchPaths.Where(path => !catalogs.ContainsKey(path) && readExistingFile(path) is not null))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray();
        return paths.IsEmpty ? null : new CratisPublicationCheck.RequiresApplicationScope(
            paths,
            "The destination's localization catalogs would change. Render the entire application so that each message ID stays in exactly one English catalog.");
    }

    static bool IsLocalizationPath(string path)
    {
        var relativePath = path[ServiceLayout.SharedFolder([path]).Length..];
        return string.Equals(relativePath, LocalizationCatalogs.CatalogFileName, StringComparison.Ordinal) ||
            string.Equals(relativePath, LocalizationCatalogs.PolicyPath, StringComparison.Ordinal) ||
            relativePath.EndsWith($"/{LocalizationCatalogs.CatalogFileName}", StringComparison.Ordinal) ||
            relativePath.StartsWith("locales/", StringComparison.Ordinal);
    }

    static string NormalizeLineEndings(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    static string? AggregatePolicyPath(string path) => _aggregatePolicyPaths.FirstOrDefault(candidate => path == candidate || path.EndsWith($"/{candidate}", StringComparison.Ordinal));

    static bool IsSplitPolicyLayout(string path, string text)
    {
        var syntax = CSharpSyntaxTree.ParseText(text).GetCompilationUnitRoot();
        if (syntax.ContainsDiagnostics) return false;
        var declarations = syntax.DescendantNodes().OfType<TypeDeclarationSyntax>().ToArray();

        return path switch
        {
            "GeneratedPolicies/Policies.cs" =>
                !declarations.Any(declaration => declaration.Identifier.ValueText.StartsWith("StagePolicy_", StringComparison.Ordinal)) &&
                declarations.OfType<ClassDeclarationSyntax>().Any(declaration => declaration.Identifier.ValueText == "Registration" &&
                    declaration.Members.OfType<FieldDeclarationSyntax>().Any(field => field.Declaration.Variables.Any(variable => variable.Identifier.ValueText == "_policies")) &&
                    declaration.Members.OfType<MethodDeclarationSyntax>().Any(method => method.Identifier.ValueText == "Add") &&
                    declaration.Members.OfType<MethodDeclarationSyntax>().Any(method => method.Identifier.ValueText == "RegisterGenerated")),
            "GeneratedPolicies/PolicyBodies.cs" => declarations is [ClassDeclarationSyntax bodies] &&
                bodies.Identifier.ValueText == "PolicyBodies" && bodies.Modifiers.Any(token => token.RawKind == (int)SyntaxKind.PartialKeyword) && bodies.Members.Count == 0,
            "TypedContexts/PolicyContext.cs" =>
                !declarations.Any(declaration => declaration.Identifier.ValueText.StartsWith("TypedContext_", StringComparison.Ordinal)) &&
                declarations.Any(declaration => declaration.Identifier.ValueText == "Claim") &&
                declarations.Any(declaration => declaration.Identifier.ValueText == "Identity") &&
                declarations.Any(declaration => declaration.Identifier.ValueText == "PolicyContextValues"),
            _ => false
        };
    }
}
