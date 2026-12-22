// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Renders the Arc mapping for generated throwing operation bodies.</summary>
internal static class UnimplementedOperationResponseRendering
{
    /// <summary>The reserved name of the generated mapper.</summary>
    internal const string TypeName = "StageUnimplementedOperationResponseMapper";

    internal static bool IsRequired(SemanticApplicationContext context) =>
        context.UnimplementedQueries.Count > 0 || context.Degradations.Exists(degradation =>
            context.Commands.ContainsKey(degradation.Diagnostic.Artifact) &&
            (string.Equals(degradation.Diagnostic.Code, ArtifactRenderDegradationCodes.UnsupportedConstruct, StringComparison.Ordinal) ||
                string.Equals(degradation.Diagnostic.Code, ArtifactRenderDegradationCodes.InlineMismatch, StringComparison.Ordinal)));

    /// <summary>Renders the mapper next to the generated policy types.</summary>
    /// <param name="context">The generated application context.</param>
    /// <returns>The generated mapper source.</returns>
    internal static RenderedFile Render(SemanticApplicationContext context) => new(
        $"GeneratedPolicies/{TypeName}.cs",

        // This fixed source has no modeled references or imports to resolve.
        new CSharpCodeBuilder().Namespace(context.PoliciesNamespace)
            .Summary("Maps Stage's unimplemented operation placeholders to a safe public response.")
            .OpenBlock($"public sealed class {TypeName} : global::Cratis.Arc.Exceptions.IExceptionResponseMapper")
            .Line("/// <inheritdoc/>")
            .OpenBlock("public bool TryMap(global::System.Exception exception, [global::System.Diagnostics.CodeAnalysis.NotNullWhenAttribute(true)] out global::Cratis.Arc.Exceptions.ExceptionResponse? response)")
            .OpenBlock("if (exception.GetType() == typeof(global::System.NotSupportedException) && (exception.Message is \"STAGE-DEGRADE-002\" or \"STAGE-DEGRADE-003\"))")
            .Line("response = new(global::System.Net.HttpStatusCode.NotImplemented, \"stage_not_implemented\");")
            .Line("return true;")
            .EndBlock()
            .BlankLine()
            .Line("response = null;")
            .Line("return false;")
            .EndBlock()
            .EndBlock()
            .ToString());
}
