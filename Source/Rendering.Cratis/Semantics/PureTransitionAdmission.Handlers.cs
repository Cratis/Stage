// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Execution;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static partial class PureTransitionAdmission
{
    internal static Verdict AnalyzeRenderedHandler(CSharpCompilation compilation, string methodName, SemanticTypedContextDescriptor descriptor, SemanticApplicationContext context)
    {
        if (compilation.GetDiagnostics().FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) is { } error)
        {
            return Reject("STAGE-ESM-019", "The rendered application does not compile.") with { WorkerDiagnostic = context.CompilerDiagnostic(error, "Rendered application") };
        }

        var tree = compilation.SyntaxTrees.Single();
        var method = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == methodName);
        return WalkRendered(compilation.GetSemanticModel(tree), method.Body!, descriptor, context);
    }

    private sealed partial class Walker
    {
        bool IsHandler => analysis.Descriptor.Role == SemanticImplementationRole.CommandHandler;

        // This mutable list is local to the handler. No interface conversion, static storage,
        // indexer or other List<T> member is admitted by this exception.
        static bool IsByteBufferList(ITypeSymbol? type) =>
            type is INamedTypeSymbol
            {
                DeclaringSyntaxReferences.IsEmpty: true,
                TypeArguments: [IArrayTypeSymbol { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte }]
            } list &&
            string.Equals(FullName(list.OriginalDefinition), "global::System.Collections.Generic.List<T>", StringComparison.Ordinal);

        static bool IsInvariantUppercase(IOperation operation) => operation is IInvocationOperation
        {
            TargetMethod: { IsStatic: false, ContainingType.SpecialType: SpecialType.System_String, Parameters.Length: 0 } method
        } && string.Equals(method.Name, "ToUpperInvariant", StringComparison.Ordinal);

        static bool IsLocalBufferMember(IOperation operation) => operation switch
        {
            IObjectCreationOperation { Arguments.Length: 0, Parent: IVariableInitializerOperation } => true,
            IInvocationOperation { Instance: ILocalReferenceOperation, TargetMethod: { Parameters.Length: 1 } method } => string.Equals(method.Name, "Add", StringComparison.Ordinal),
            IPropertyReferenceOperation { Instance: ILocalReferenceOperation, Property: var property } => string.Equals(property.Name, "Count", StringComparison.Ordinal),
            _ => false
        };

        // The only compute-specific call is a generated outlet method on the actual factory parameter.
        // Its arguments still pass through the ordinary operation walker.
        bool IsComputeOutlet(IOperation operation) =>
            analysis.Descriptor.Role == SemanticImplementationRole.WorkflowCompute &&
            operation is IInvocationOperation { Instance: IParameterReferenceOperation receiver, TargetMethod: { IsStatic: false } method } &&
            root.Syntax is BlockSyntax { Parent: MethodDeclarationSyntax declaration } &&
            model.GetDeclaredSymbol(declaration) is { Parameters: [_, var factory] } body &&
            SymbolEqualityComparer.Default.Equals(receiver.Parameter, factory) &&
            SymbolEqualityComparer.Default.Equals(method.ContainingType, factory.Type) &&
            SymbolEqualityComparer.Default.Equals(method.ReturnType, body.ReturnType) &&
            analysis.Descriptor.Compute!.Outlets.Any(outlet => BodyUnitAdmission.ComputeIdentifier(outlet) == method.Name);

        bool IsHandlerBuffer(ITypeSymbol type) => IsHandler && IsByteBufferList(type);

        string? HandlerMemberEntry(IOperation operation, ISymbol symbol)
        {
            if (!IsHandler) return null;

            if (IsInvariantUppercase(operation)) return "string";
            return IsByteBufferList(symbol.ContainingType) && IsLocalBufferMember(operation) ? "collections" : null;
        }
    }
}
