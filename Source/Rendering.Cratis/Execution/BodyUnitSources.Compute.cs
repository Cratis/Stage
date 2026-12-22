// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.Stage.Rendering.Cratis.Execution;

internal static partial class BodyUnitSources
{
    internal const string ComputeBodyMethod = "RunBody";
    internal const string ComputeEntryMethod = "Invoke";

    internal static ComputeSources RenderCompute(
        SemanticApplicationContext context, SemanticTypedContextDescriptor descriptor, BodyComputeShape shape, BlockSyntax body)
    {
        using var qualified = QualifiedSpelling.Begin();
        var wrapper = context.ContextNames.ContextWrapper(descriptor);
        var modeled = context.GeneratedTypes.Select(type => type.Name).ToArray();
        var entry = Unique(context.ContextNames.ComputeEntry(descriptor), modeled);
        var names = modeled.Concat(shape.Outlets.Select(BodyUnitAdmission.ComputeIdentifier)).ToArray();
        var factory = Unique("Outlets", names);
        var answer = Unique("Answer", names.Append(factory));
        var implicitNext = shape.Outlets is [var onlyOutlet] && onlyOutlet == "next";
        var result = implicitNext
            ? Unique("__next", body.DescendantTokens().Select(token => BodyUnitAdmission.ComputeIdentifier(token.ValueText)))
            : "result";
        var fieldNames = shape.Returns.Select(field => field.Name).ToArray();
        if (implicitNext) body = (BlockSyntax)new NextReturn(fieldNames, result).Visit(body)!;
        var statements = string.Concat(body.Statements.Select(statement => statement.ToFullString()));
        var types = new SemanticTypeSystem(context);
        var returns = descriptor.Compute!.Returns;
        var parameters = string.Join(", ", returns.Select(field => $"{types.Type(field.Type.ModelType!)} {Escape(field.Name)}"));
        var nulls = string.Join(" || ", returns.Where(field => !field.Type.ModelType!.IsOptional && IsReference(field.Type.ModelType!, context))
            .Select(field => $"{Escape(field.Name)} is null"));
        var rejectNull = nulls.Length == 0
            ? string.Empty
            : $"{nulls} ? throw new global::System.ArgumentException(\"A required compute field is null.\") : ";
        var values = string.Join(", ", fieldNames.Select(Escape));
        var arguments = values.Length == 0 ? string.Empty : ", " + values;
        var methods = string.Join('\n', shape.Outlets.Select(outlet =>
            $"public {answer} {Escape(outlet)}({parameters}) => " +
            $"{rejectNull}new {answer}([{SymbolDisplay.FormatLiteral(outlet, true)}{arguments}]);"));
        var authored = $$"""
            namespace {{context.TypedContextsNamespace}};
            public static class {{entry}}
            {
                private sealed class {{answer}}
                {
                    private {{answer}}(object?[] fields) => Fields = fields;
                    public object?[] Fields { get; }
                    public sealed class {{factory}}
                    {
                        {{methods}}
                    }
                }
                private static {{answer}}? {{ComputeBodyMethod}}({{wrapper}} context, {{answer}}.{{factory}} {{result}})
                {{body.ToFullString()}}

                public static object?[]? {{ComputeEntryMethod}}({{wrapper}} context) => {{ComputeBodyMethod}}(context, new {{answer}}.{{factory}}())?.Fields;
            }
            """;
        var subject = context.ReadModels[descriptor.Members.Single(member => member.Name == "Subject").Type.Shape!.Value];
        var subjectType = Identifiers.ToPascalCase(subject.Name);
        var subjectProperties = string.Join(", ", subject.Properties.Select(property => $"{types.Type(property.Type)} {Identifiers.ToPascalCase(property.Name)}"));
        var subjectNamespace = SliceNaming.Namespace(context.RootNamespace, context.DeclaringSlice(subject.Id).Path);
        var subjectSource = $"namespace {subjectNamespace} {{ public record {subjectType}({subjectProperties}); }}";
        var events = descriptor.Members.Where(member => member.Source.Kind == SemanticContextSourceKinds.TriggerFact)
            .Select(member => context.Events[member.Type.Shape!.Value]);
        return new(
            [
                authored, SemanticBodyCompilation.ImplicitUsings, SemanticTypedContextRenderer.Render(descriptor, context).Content, subjectSource,
                .. SemanticBodyDeclarations.Events(context, events), .. SemanticBodyDeclarations.RealConcepts(context),
                .. context.Application.Types.Select(type => SemanticCommonArtifactRenderer.Render(type, context, qualified: true).Content)
            ],
            $"{context.TypedContextsNamespace}.{entry}",
            $"{context.TypedContextsNamespace}.{wrapper}",
            statements);
    }

    static bool IsReference(SemanticTypeReference type, SemanticApplicationContext context) => type.IsCollection || type.Kind switch
    {
        SemanticTypeReferenceKind.CompositeType => true,
        SemanticTypeReferenceKind.Concept => context.Concepts[type.Target].Values.IsEmpty,
        _ => type.Primitive == SemanticPrimitiveType.Text
    };

    static string Escape(string name)
    {
        var identifier = BodyUnitAdmission.ComputeIdentifier(name);
        return SyntaxFacts.GetKeywordKind(identifier) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(identifier) == SyntaxKind.None
            ? name
            : $"@{name}";
    }

    static string Unique(string stem, IEnumerable<string> names)
    {
        var used = names.ToHashSet(StringComparer.Ordinal);
        while (used.Contains(stem)) stem += "_";
        return stem;
    }

    sealed class NextReturn(IReadOnlyList<string> fields, string factory) : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitLocalFunctionStatement(LocalFunctionStatementSyntax node) => node;
        public override SyntaxNode? VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax node) => node;
        public override SyntaxNode? VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax node) => node;
        public override SyntaxNode? VisitAnonymousMethodExpression(AnonymousMethodExpressionSyntax node) => node;

        public override SyntaxNode? VisitReturnStatement(ReturnStatementSyntax node)
        {
            var expression = node.Expression;
            while (expression is ParenthesizedExpressionSyntax parentheses) expression = parentheses.Expression;
            if (expression is not AnonymousObjectCreationExpressionSyntax answer) return node;
            var declared = fields.ToDictionary(BodyUnitAdmission.ComputeIdentifier, StringComparer.Ordinal);
            var names = answer.Initializers.Select(initializer =>
                Name(initializer) is { } name ? BodyUnitAdmission.ComputeIdentifier(name) : string.Empty).ToArray();
            if (names.Length != fields.Count || !declared.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(names))
            {
                throw new InvalidTypedContext("The single-next answer must contain exactly the declared return names.");
            }
            var arguments = answer.Initializers.Select((initializer, index) => SyntaxFactory.Argument(initializer.Expression)
                .WithNameColon(SyntaxFactory.NameColon(SyntaxFactory.IdentifierName(Escape(declared[names[index]])))));
            return node.WithExpression(SyntaxFactory.InvocationExpression(
                SyntaxFactory.ParseExpression($"{factory}.next"),
                SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(arguments))).WithTriviaFrom(node.Expression!));
        }

        static string? Name(AnonymousObjectMemberDeclaratorSyntax field) => field.NameEquals?.Name.Identifier.ValueText ?? field.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            _ => null
        };
    }

    internal sealed record ComputeSources(string[] Sources, string EntryType, string WrapperType, string BodyStatements);
}
