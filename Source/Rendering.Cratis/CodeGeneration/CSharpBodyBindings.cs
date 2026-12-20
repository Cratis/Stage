// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.Naming;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.Stage.Rendering.Cratis.CodeGeneration;

/// <summary>
/// Finds which generated bindings an authored body actually uses.
/// </summary>
internal static class CSharpBodyBindings
{
    static readonly HashSet<SyntaxKind> _declarations =
    [
        SyntaxKind.VariableDeclarator, SyntaxKind.SingleVariableDesignation, SyntaxKind.ForEachStatement,
        SyntaxKind.CatchDeclaration, SyntaxKind.Parameter, SyntaxKind.LocalFunctionStatement, SyntaxKind.TypeParameter,
        SyntaxKind.FromClause, SyntaxKind.LetClause, SyntaxKind.JoinClause, SyntaxKind.JoinIntoClause, SyntaxKind.QueryContinuation
    ];

    /// <summary>
    /// Selects the candidate names a body references as simple names. An escaped identifier such as @class matches its unescaped name, and a
    /// member accessed through another object such as other.Title is not a reference.
    /// </summary>
    /// <param name="body">The authored statements.</param>
    /// <param name="candidates">The binding names the generated code could declare, already normalized to the emitted local names.</param>
    /// <returns>The referenced candidates, in candidate order, without duplicates.</returns>
    internal static IReadOnlyList<string> Referenced(string body, IEnumerable<string> candidates)
    {
        var names = candidates.Distinct(StringComparer.Ordinal).ToArray();
        if (names.Length == 0) return [];
        var used = ReferencedNames(ParseBody(body));
        return [.. names.Where(used.Contains)];
    }

    /// <summary>
    /// Selects referenced PascalCase event locals, followed by referenced camelCase aliases that are unique, not reserved, and not declared by the body.
    /// </summary>
    /// <param name="body">The authored statements.</param>
    /// <param name="propertyNames">The triggering-event property names in declaration order.</param>
    /// <returns>The emitted local names and their corresponding event properties.</returns>
    internal static IReadOnlyList<(string Local, string Property)> EventLocals(string body, IEnumerable<string> propertyNames) =>
        EventLocals(ParseBody(body), propertyNames);

    /// <summary>
    /// Selects referenced PascalCase event locals, followed by referenced camelCase aliases that do not collide with other bindings or declarations.
    /// </summary>
    /// <param name="body">The parsed authored statements.</param>
    /// <param name="propertyNames">The triggering-event property names in declaration order.</param>
    /// <returns>The emitted local names and their corresponding event properties.</returns>
    internal static IReadOnlyList<(string Local, string Property)> EventLocals(SyntaxNode body, IEnumerable<string> propertyNames)
    {
        var properties = propertyNames.Select(Identifiers.ToPascalCase).ToArray();
        if (properties.Length == 0) return [];
        var used = ReferencedNames(body);
        var pascalLocals = properties.Distinct(StringComparer.Ordinal).Where(used.Contains).Select(name => (name, name));
        var unavailable = DeclaredNames(body).Concat(properties).Concat(["event", "context"]).ToHashSet(StringComparer.Ordinal);
        var aliases = properties.GroupBy(Identifiers.ToCamelCase, StringComparer.Ordinal)
            .Where(group => used.Contains(group.Key) && !unavailable.Contains(group.Key) && group.Count() == 1)
            .Select(group => (Identifiers.EscapeKeyword(group.Key), group.Single()));
        return [.. pascalLocals, .. aliases];
    }

    /// <summary>
    /// Finds unescaped names declared by the body, so a camelCase alias cannot shadow an authored declaration.
    /// </summary>
    /// <param name="node">The parsed authored statements.</param>
    /// <returns>The declared names in syntax order.</returns>
    internal static IEnumerable<string> DeclaredNames(SyntaxNode node) => node.DescendantNodes().Select(DeclaredName).OfType<string>();

    static StatementSyntax ParseBody(string body) => SyntaxFactory.ParseStatement("{\n" + body + "\n}");

    static HashSet<string> ReferencedNames(SyntaxNode body) => body.DescendantNodes().OfType<IdentifierNameSyntax>()
        .Where(IsSimpleReference)
        .Select(name => name.Identifier.ValueText)
        .ToHashSet(StringComparer.Ordinal);

    static string? DeclaredName(SyntaxNode node) => _declarations.Contains(node.Kind())
        ? node.ChildTokens().FirstOrDefault(token => token.IsKind(SyntaxKind.IdentifierToken)).ValueText
        : null;

    static bool IsSimpleReference(IdentifierNameSyntax name) => name.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Name != name,
        MemberBindingExpressionSyntax => false,
        NameColonSyntax => false,
        NameEqualsSyntax => false,
        AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax initializer } assignment when IsMemberInitializer(initializer) => assignment.Left != name,
        _ => true
    };

    static bool IsMemberInitializer(InitializerExpressionSyntax initializer) =>
        initializer.IsKind(SyntaxKind.ObjectInitializerExpression) || initializer.IsKind(SyntaxKind.WithInitializerExpression);
}
