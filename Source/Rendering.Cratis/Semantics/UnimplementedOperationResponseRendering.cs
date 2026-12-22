// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Renders the Arc mapping for generated throwing operation bodies.</summary>
internal static class UnimplementedOperationResponseRendering
{
    /// <summary>The reserved name of the generated mapper.</summary>
    internal const string TypeName = "StageUnimplementedOperationResponseMapper";

    /// <summary>Renders the mapper next to the generated policy types.</summary>
    internal static RenderedFile Render(SemanticApplicationContext context) => new(
        $"GeneratedPolicies/{TypeName}.cs",
        context.CodeBuilder().Namespace(context.PoliciesNamespace)
            .Using("Cratis.Arc.Exceptions")
            .Using("System.Diagnostics.CodeAnalysis")
            .Using("System.Net")
            .Summary("Maps Stage's unimplemented operation placeholders to a safe public response.")
            .OpenBlock($"public sealed class {TypeName} : IExceptionResponseMapper")
            .Line("/// <inheritdoc/>")
            .OpenBlock("public bool TryMap(global::System.Exception exception, [NotNullWhen(true)] out ExceptionResponse? response)")
            .OpenBlock("if (exception.GetType() == typeof(global::System.NotSupportedException) && (exception.Message is \"STAGE-DEGRADE-002\" or \"STAGE-DEGRADE-003\"))")
            .Line("response = new(HttpStatusCode.NotImplemented, \"stage_not_implemented\");")
            .Line("return true;")
            .EndBlock()
            .BlankLine()
            .Line("response = null;")
            .Line("return false;")
            .EndBlock()
            .EndBlock()
            .ToString());
}
