// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Emits the portable tenant token shared by reducer and validation bodies.</summary>
internal static class SemanticReducerContextRuntime
{
    internal static RenderedFile Render(SemanticApplicationContext context, bool reducer = true) =>
        Render(context.RootNamespace, context.CodeBuilder(), reducer);

    internal static RenderedFile RenderTenant(string rootNamespace) => Render(rootNamespace, new CSharpCodeBuilder(), false);

    internal static void DeclareTenantId(CSharpCodeBuilder builder) =>
        builder.OpenBlock("public record TenantId(string Value)")
            .Line("public static readonly TenantId Default = new(\"00000000-0000-0000-0000-000000000000\");")
            .Line("public static readonly TenantId NotSet = new(string.Empty);")
            .Line("public static implicit operator string(TenantId tenant) => tenant.Value;")
            .Line("public static implicit operator TenantId(string value) => new(value);")
            .EndBlock();

    static RenderedFile Render(string rootNamespace, CSharpCodeBuilder builder, bool reducer)
    {
        builder.Namespace($"{rootNamespace}.TypedContexts");
        DeclareTenantId(builder);
        if (reducer)
        {
            builder.BlankLine()
                .OpenBlock("internal static class ReducerContextValues")
                .OpenBlock("public static TenantId Tenant(global::Cratis.Chronicle.EventStoreNamespaceName name)")
                .Line($"return new TenantId(global::{rootNamespace}.GeneratedTenancy.PortableTenantValues.Translate(name.Value, global::Cratis.Chronicle.EventStoreNamespaceName.Default.Value, global::Cratis.Chronicle.EventStoreNamespaceName.NotSet.Value));")
                .EndBlock()
                .EndBlock();
        }
        return new(Path.Combine("TypedContexts", "TenantId.cs"), builder.ToString());
    }
}
