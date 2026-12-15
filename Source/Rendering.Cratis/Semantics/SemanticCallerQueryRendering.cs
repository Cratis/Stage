// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Renders a server-owned query key and its Arc authorization binding.</summary>
/// <param name="query">The keyed query being rendered.</param>
/// <param name="types">The type names in the generated artifact.</param>
/// <param name="context">The application's generated namespace.</param>
internal sealed class SemanticCallerQueryRendering(SemanticKeyedQuery query, SemanticTypeSystem types, SemanticApplicationContext context)
{
    internal const string Dependencies = "global::Cratis.Arc.Queries.IQueryContextManager __stageQueryContexts, global::Cratis.Arc.Authorization.ICurrentPrincipalAccessor __stagePrincipalAccessor";

    internal static void AppendRuntime(CSharpCodeBuilder builder) => builder.BlankLine()
        .Line("// Bind once before any policy or query read. Arc carries the approved scope through invocation and live subscription setup.")
        .OpenBlock("internal static bool BindCallerQueryKey(global::Cratis.Arc.Authorization.AuthorizationPolicyContext context, bool useId)")
        .Line("if (context.Principal.Identity?.IsAuthenticated != true || context.Resource is not global::Cratis.Arc.Queries.QueryContext query) return false;")
        .Line("var key = useId ? CallerId(context) : context.Principal.Identity.Name;")
        .Line("if (!useId && string.IsNullOrEmpty(key)) key = context.Principal.FindFirst(\"preferred_username\")?.Value;")
        .Line("if (string.IsNullOrEmpty(key)) return false;")
        .Line("query.SubscriptionScope = key;")
        .Line("return true;")
        .EndBlock().BlankLine()
        .ExpressionMember(
            "internal static string CallerQueryKey(global::System.Security.Claims.ClaimsPrincipal? principal, global::Cratis.Arc.Queries.QueryContext query)",
            "principal?.Identity?.IsAuthenticated == true && query.SubscriptionScope is string { Length: > 0 } key ? key : throw new global::Cratis.Arc.Authorization.AuthorizationIdentityChanged()");

    internal static void AppendAttribute(CSharpCodeBuilder builder) => builder.BlankLine()
        .Attribute("global::System.AttributeUsage(global::System.AttributeTargets.Method)")
        .Line("internal sealed class CallerSourcedQueryAttribute : global::System.Attribute;");

    internal void BindArgument(CSharpCodeBuilder builder)
    {
        if (query.Argument is not { Source: not null } argument) return;

        var key = $"global::{context.RootNamespace}.GeneratedPolicies.PolicyValues.CallerQueryKey(__stagePrincipalAccessor.Current, __stageQueryContexts.Current)";
        var value = argument.Type.Kind == SemanticTypeReferenceKind.Concept ? $"new {types.Type(argument.Type)}({key})" : key;
        builder.Line($"var {Identifiers.EscapeKeyword(Identifiers.ToCamelCase(argument.Name))} = {value};");
    }

    internal void Member(CSharpCodeBuilder builder, string declaration, string expression)
    {
        if (query.Argument?.Source is null)
        {
            builder.ExpressionMember(declaration, expression);
            return;
        }

        builder.OpenBlock(declaration);
        BindArgument(builder);
        builder.Line($"return {expression};").EndBlock();
    }
}
