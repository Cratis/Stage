// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using LanguageVersion = Microsoft.CodeAnalysis.CSharp.LanguageVersion;

namespace Cratis.Stage.Rendering.Cratis.Execution;

public static partial class BodyUnitCompiler
{
    static BodyUnitEntry CompileCompute(
        SemanticApplicationContext context, SemanticImplementationRequirement requirement, string cacheDirectory, Action emitting)
    {
        try
        {
            var (descriptor, shape, body, refusal) = BodyUnitAdmission.AdmitCompute(context, requirement);
            if (refusal is not null) return refusal;

            // Lower only the single-next return envelope before checking its expressions against the ordinary pure subset.
            var singleNext = shape!.Outlets is [var outlet] && outlet == "next";
            var (block, rejection) = PureTransitionAdmission.ParseBody(
                body!, context.TypedContextTypeNames, "workflow compute", enforcePurity: !singleNext);
            if (rejection is not null) return BodyUnitAdmission.Refuse(requirement, rejection.Code!, rejection.Reason!);
            var unit = BodyUnitSources.RenderCompute(context, descriptor!, shape, block!);
            if (singleNext &&
                PureTransitionAdmission.ParseBody(unit.BodyStatements, context.TypedContextTypeNames, "workflow compute").Rejection is { } lowered)
            {
                return BodyUnitAdmission.Refuse(requirement, lowered.Code!, lowered.Reason!);
            }

            var members = StateProperties(context).ToArray();
            var build = new UnitBuild(unit.Sources, References(context), LanguageVersion.CSharp14, (hash, peSha) => new BodyUnitEntry(
                requirement.RequirementId,
                requirement.Role.ToString(),
                true,
                UnitHash: hash,
                PeSha256: peSha,
                EntryType: unit.EntryType,
                EntryMethod: BodyUnitSources.ComputeEntryMethod,
                WrapperType: unit.WrapperType)
            {
                BodySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body!))),
                Compute = shape,
                PropertyNames = members.DistinctBy(member => member.Property.Id).ToImmutableDictionary(
                    member => member.Property.Id.ToString(), member => Identifiers.ToPascalCase(member.Property.Name)),
                StateMembers = members.ToImmutableDictionary(
                    member => $"{member.Type}.{Identifiers.ToPascalCase(member.Property.Name)}", member => member.Property.Id.ToString()),
                EnumValues = EnumValues(context)
            });
            return BuildCompute(new(context, requirement, descriptor!, cacheDirectory, emitting), build);
        }
        catch (InvalidTypedContext exception)
        {
            return BodyUnitAdmission.Refuse(requirement, "STAGE-ESM-021", exception.Message);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException or
            UnsupportedSemanticRendering or KeyNotFoundException)
        {
            return BodyUnitAdmission.Refuse(requirement, "STAGE-ESM-021", "Compute compilation or pinned references are unavailable.");
        }
    }

    static BodyUnitEntry BuildCompute(UnitScope scope, UnitBuild build)
    {
        var hash = Hash(scope.Context, scope.Descriptor, new(build.Sources, build.References, build.Language.ToString()));
        var trees = build.Sources.Select((source, index) => CSharpSyntaxTree.ParseText(
            source,
            new CSharpParseOptions(build.Language),
            scope.Context.WorkerTree(index))).ToArray();
        var compilation = CSharpCompilation.Create(
            $"BodyUnit_{hash}",
            trees,
            build.References,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release,
                deterministic: true,
                nullableContextOptions: NullableContextOptions.Enable));
        if (compilation.GetDiagnostics().FirstOrDefault(diagnostic =>
                diagnostic.Severity == DiagnosticSeverity.Error || diagnostic.Id == "CS8625" || diagnostic.Id == "CS8604") is { } error)
        {
            return BodyUnitAdmission.Refuse(
                scope.Requirement,
                "STAGE-ESM-019",
                "Workflow compute body does not compile.",
                scope.Context.CompilerDiagnostic(error, "Workflow compute body"));
        }

        var method = trees[0].GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method =>
            method.Identifier.ValueText == BodyUnitSources.ComputeBodyMethod &&
            method.Parent is ClassDeclarationSyntax { Parent: FileScopedNamespaceDeclarationSyntax });
        var verdict = PureTransitionAdmission.WalkRendered(compilation.GetSemanticModel(trees[0]), method.Body!, scope.Descriptor, scope.Context);
        if (!verdict.Accepted) return BodyUnitAdmission.Refuse(scope.Requirement, verdict.Code!, verdict.Reason!, verdict.WorkerDiagnostic);

        // The cached manifest only locates the assembly; the shape replies are checked against always comes from this compilation.
        return BodyUnitCache.Read(scope.CacheDirectory, hash) is { PeSha256: { } peSha }
            ? build.Entry(hash, peSha)
            : EmitUnit(scope, build, hash, compilation);
    }
}
