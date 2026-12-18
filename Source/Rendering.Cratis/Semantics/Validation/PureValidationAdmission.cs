// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Validation;

/// <summary>
/// Admits validation bodies against the same app-local context and body declarations that are emitted.
/// </summary>
internal static partial class PureValidationAdmission
{
    enum AnalysisMode
    {
        Reads,
        Rendered
    }

    internal static PureTransitionAdmission.Verdict Analyze(string body, SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor, SemanticImplementationRequirement requirement) =>
        new Analysis(context, descriptor, requirement).Analyze(body, AnalysisMode.Rendered);

    internal static PureTransitionAdmission.Verdict AnalyzeReads(string body, SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor, SemanticImplementationRequirement requirement) =>
        new Analysis(context, descriptor, requirement).Analyze(body, AnalysisMode.Reads);

    static PureTransitionAdmission.Verdict Reject(string code, string reason) => new(code, reason, [], []);

    sealed class Analysis(SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor, SemanticImplementationRequirement requirement)
    {
        internal PureTransitionAdmission.Verdict Analyze(string body, AnalysisMode mode)
        {
            if (SemanticValidationContextRuntime.UnsupportedAnalysisMember(context, descriptor) is { } unsupported)
            {
                return Reject("STAGE-ESM-021", $"Validation context member '{unsupported.Name}' has unsupported runtime token '{unsupported.Type.RuntimeToken}'.");
            }
            var generated = context.Application.Concepts.Select(concept => Naming.Identifiers.ToPascalCase(concept.Name))
                .Concat(context.Application.Types.Select(type => Naming.Identifiers.ToPascalCase(type.Name)))
                .Concat(context.Commands.Values.Select(command => Naming.Identifiers.ToPascalCase(command.Name))).ToHashSet(StringComparer.Ordinal);
            var parsed = PureTransitionAdmission.ParseBody(body, generated, "validation", validationIterator: SemanticValidationContextRuntime.IsIterator(descriptor));
            if (parsed.Rejection is not null) return parsed.Rejection;
            MetadataReference[] references;
            try
            {
                references = PureTransitionAdmission.AnalysisReferences(context.TargetFramework);
            }
            catch (InvalidOperationException exception)
            {
                return Reject("STAGE-ESM-021", exception.Message);
            }

            return AnalyzeCompilation(body, references, mode);
        }

        static Diagnostic? FirstError(CSharpCompilation compilation) => compilation.GetDiagnostics().FirstOrDefault(diagnostic =>
            diagnostic.Severity == DiagnosticSeverity.Error || (diagnostic.Severity == DiagnosticSeverity.Warning && !diagnostic.IsSuppressed));

        PureTransitionAdmission.Verdict AnalyzeCompilation(string body, MetadataReference[] references, AnalysisMode mode)
        {
            var code = SemanticValidationContextRuntime.RenderBodies(context, [(descriptor, body)], analysis: true).Content;
            var options = new CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Latest);
            var tree = CSharpSyntaxTree.ParseText(code, options, context.WorkerTree(0));
            var declarations = "global using System; global using System.Collections.Generic; global using System.Linq; global using System.IO; global using System.Net.Http; global using System.Threading; global using System.Threading.Tasks;\n" + SemanticValidationContextRuntime.AnalysisDeclarations(context);
            var compilation = CSharpCompilation.Create(
                "PureValidationAnalysis",
                [CSharpSyntaxTree.ParseText(declarations, options), CSharpSyntaxTree.ParseText(SemanticValidationContextRuntime.RenderWrapper(context, descriptor, analysis: true).Content, options), tree],
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
            var model = compilation.GetSemanticModel(tree);
            var method = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
            var rejection = TargetRejection(method, model, descriptor, context.TypedContextTypeNames) ?? ShadowRejection(tree, model) ?? CompilationRejection(compilation, method, body);
            if (rejection is not null) return rejection;
            var verdict = PureTransitionAdmission.Walk(model, method.Body!, descriptor, context);
            if (verdict.Accepted && UnavailableOperationType(method, model, verdict) is { } unavailable) return unavailable;
            if (!RequiresRenderedVerification(verdict, mode)) return verdict;
            return VerifyRenderedBody(compilation, tree, body) ?? verdict;
        }

        bool RequiresRenderedVerification(PureTransitionAdmission.Verdict verdict, AnalysisMode mode) =>
            verdict.Accepted && mode == AnalysisMode.Rendered && SemanticValidationContextRuntime.IsIterator(descriptor);

        PureTransitionAdmission.Verdict? UnavailableOperationType(MethodDeclarationSyntax method, SemanticModel model, PureTransitionAdmission.Verdict verdict)
        {
            var types = method.Body!.DescendantNodes().OfType<SimpleNameSyntax>()
                .Select(name => model.GetSymbolInfo(name).Symbol).OfType<INamedTypeSymbol>()
                .Where(type => type.ContainingNamespace.ToDisplayString() == $"{context.RootNamespace}.TypedContexts");
            var missing = types.FirstOrDefault(type => type.Name switch
            {
                "TenantId" => !verdict.ContextReads.Contains("Tenant"),
                "CausedBy" => !verdict.ContextReads.Contains("CausedBy"),
                _ => false
            });
            return missing is null ? null : Reject("STAGE-ESM-019", $"Validation type '{missing.Name}' is only emitted for a body that reads its operation context member.");
        }

        PureTransitionAdmission.Verdict? ShadowRejection(SyntaxTree tree, SemanticModel model)
        {
            var references = PureTransitionAdmission.MethodTypeReferences(tree, model, SemanticValidationContextRuntime.Method(context, descriptor));
            var method = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
            var boundTypes = method.Body!.DescendantNodes().OfType<SimpleNameSyntax>()
                .Select(name => model.GetSymbolInfo(name).Symbol).OfType<INamedTypeSymbol>().ToArray();
            var shadowed = AuditedShadow(references) ?? NamespaceShadow(references, boundTypes) ?? OwnerShadow(boundTypes);
            return shadowed is null ? null : Reject("STAGE-ESM-022", $"Generated declaration '{shadowed}' shadows a validation body type.");
        }

        string? AuditedShadow(HashSet<(string Name, string? Namespace)> references) =>
            context.Application.Concepts.Select(concept => Naming.Identifiers.ToPascalCase(concept.Name))
                .Concat(context.Application.Types.Select(type => Naming.Identifiers.ToPascalCase(type.Name)))
                .FirstOrDefault(name => references.Any(reference => reference.Name == name && PureTransitionAdmission.ShadowsAuditedName(name)));

        string? NamespaceShadow(HashSet<(string Name, string? Namespace)> references, INamedTypeSymbol[] boundTypes)
        {
            var commands = context.Commands.Values.Select(command => (Naming.Identifiers.ToPascalCase(command.Name), Naming.SliceNaming.Namespace(context.RootNamespace, context.DeclaringSlice(command.Id).Path))).ToHashSet();
            var commandTypes = boundTypes.Where(type => commands.Contains((type.Name, type.ContainingNamespace.ToDisplayString()))).Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
            return context.NamespacePaths.GroupBy(path => path.Split('.')[^1], StringComparer.Ordinal).FirstOrDefault(group =>
                references.Any(reference => !commandTypes.Contains(reference.Name) && reference.Name == group.Key &&
                    (reference.Namespace is null || group.Any(path => path != reference.Namespace))))?.Key;
        }

        string? OwnerShadow(INamedTypeSymbol[] boundTypes)
        {
            var ownerNamespace = SemanticValidationContextRuntime.OwnerNamespace(context, descriptor.OperationId!.Value);
            return SemanticCratisAdmission.NamingReservations(context, context.AllSlices).FirstOrDefault(peer =>
            {
                var peerNamespace = $"{context.RootNamespace}.{peer.Namespace}";
                return (ownerNamespace == peerNamespace || ownerNamespace.StartsWith(peerNamespace + ".", StringComparison.Ordinal)) &&
                    boundTypes.Any(type => type.Name == peer.Name && type.ContainingNamespace.ToDisplayString() != peerNamespace);
            })?.Name;
        }

        PureTransitionAdmission.Verdict? CompilationRejection(CSharpCompilation compilation, MethodDeclarationSyntax method, string body)
        {
            var error = FirstError(compilation);
            if (error is null) return null;
            var code = method.SyntaxTree.GetText().ToString();
            var location = CSharpInlineIndentation.Locate(code, body, method.Body!.OpenBraceToken.Span.End);
            var detail = $"{error.Id}: {error.GetMessage(CultureInfo.InvariantCulture)}";
            if (location is null || error.Location.SourceTree != method.SyntaxTree || error.Location.SourceSpan.Start < location.Start || error.Location.SourceSpan.Start > location.Start + location.Length)
                return Reject("STAGE-ESM-021", $"Internal validation analysis compilation error: {detail}") with { WorkerDiagnostic = context.CompilerDiagnostic(error, "Internal validation analysis compilation error") };
            var offset = location.ToBody(error.Location.SourceSpan.Start - location.Start);
            var source = $"Validation body {PureTransitionAdmission.SourceLocation(requirement, body, offset)}";
            return Reject("STAGE-ESM-019", $"{source}: {detail}") with { WorkerDiagnostic = context.CompilerDiagnostic(error, source) };
        }

        // Keep original-body purity and source locations, then compile the exact invariant rewrite that will be emitted.
        PureTransitionAdmission.Verdict? VerifyRenderedBody(CSharpCompilation compilation, SyntaxTree original, string body)
        {
            string content;
            using (QualifiedSpelling.Begin())
            {
                content = SemanticValidationContextRuntime.RenderBodies(context, [(descriptor, body)]).Content;
            }

            var rendered = CSharpSyntaxTree.ParseText(content, (CSharpParseOptions)original.Options, context.WorkerTree(0));
            var error = FirstError(compilation.ReplaceSyntaxTree(original, rendered));
            return error is null ? null : Reject("STAGE-ESM-019", $"Invariant validation rewrite {error.Id}: {error.GetMessage(CultureInfo.InvariantCulture)}") with { WorkerDiagnostic = context.CompilerDiagnostic(error, "Invariant validation rewrite") };
        }
    }
}
