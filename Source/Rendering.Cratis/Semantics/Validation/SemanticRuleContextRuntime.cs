// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Validation;

/// <summary>Emits portable rule values sourced only from Arc's validation operation snapshot.</summary>
internal static class SemanticRuleContextRuntime
{
    internal static string RuntimeType(string rootNamespace, string? token) => token switch
    {
        SemanticContextRuntimeTokens.TenantId => $"global::{rootNamespace}.TypedContexts.TenantId",
        SemanticContextRuntimeTokens.CausedBy => $"global::{rootNamespace}.TypedContexts.CausedBy",
        _ => throw new ArgumentOutOfRangeException(nameof(token))
    };

    internal static RenderedFile Render(string rootNamespace, (bool Tenant, bool CausedBy) reads)
    {
        var builder = new CSharpCodeBuilder().Namespace($"{rootNamespace}.TypedContexts");
        if (reads.CausedBy)
        {
            DeclareCausedBy(builder);
            builder.BlankLine();
        }

        const string validation = "global::Cratis.Arc.Validation.ValidationContextOperationExtensions";
        builder.OpenBlock("internal static class RuleContextValues");
        if (reads.Tenant)
        {
            const string tenantId = "global::Cratis.Arc.Tenancy.TenantId";
            builder.OpenBlock("public static TenantId Tenant(global::FluentValidation.IValidationContext validation)")
                .Line($"var tenant = {validation}.GetTenant(validation);")
                .Line($"return new TenantId(global::{rootNamespace}.GeneratedTenancy.PortableTenantValues.Translate(tenant.Value, {tenantId}.Default.Value, {tenantId}.NotSet.Value));")
                .EndBlock();
        }
        if (reads.CausedBy)
        {
            if (reads.Tenant) builder.BlankLine();
            builder.Summary("Maps anonymous operations to NotSet and preserves Arc's trusted system identity.")
                .OpenBlock("public static CausedBy CausedBy(global::FluentValidation.IValidationContext validation)")
                .Line($"var identity = {validation}.GetCausedBy(validation);")
                .Line($"return identity.IsAnonymous ? global::{rootNamespace}.TypedContexts.CausedBy.NotSet : new(identity.Subject.Value, identity.Name.Value, identity.UserName.Value);")
                .EndBlock();
        }
        builder.EndBlock();
        return new(Path.Combine("TypedContexts", "RuleContext.cs"), builder.ToString());
    }

    internal static string AnalysisDeclarations(string rootNamespace)
    {
        var builder = new CSharpCodeBuilder().OpenBlock($"namespace {rootNamespace}.TypedContexts");
        SemanticReducerContextRuntime.DeclareTenantId(builder);
        DeclareCausedBy(builder);
        return builder.EndBlock().ToString();
    }

    static void DeclareCausedBy(CSharpCodeBuilder builder) =>
        builder.OpenBlock("public record CausedBy(string Subject, string Name, string UserName)")
            .Line("public static readonly CausedBy NotSet = new(string.Empty, string.Empty, string.Empty);")
            .EndBlock();
}
