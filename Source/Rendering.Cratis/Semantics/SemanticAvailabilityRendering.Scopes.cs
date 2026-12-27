// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders module, feature and slice gates as availability scope markers, one in each gated namespace.
/// </summary>
/// <remarks>
/// Arc finds scope markers through type discovery, and a marker it does not find leaves its namespace open, so the
/// generated application refuses to start when any of them is missing.
/// </remarks>
internal static partial class SemanticAvailabilityRendering
{
    // Generated PascalCase names never hold an underscore inside a name, so no modeled type can take this one.
    const string Marker = "StageAvailabilityScope_Gate";

    static IReadOnlyList<SemanticAvailabilityGate> ScopeGates(SemanticApplicationContext context) =>
        [.. Gates(context).Where(gate => !gate.IsType).OrderBy(gate => gate.Key, StringComparer.Ordinal)];

    static string RenderScopeGates(SemanticApplicationContext context, IReadOnlyList<SemanticAvailabilityGate> gates)
    {
        var generated = $"{context.RootNamespace}.GeneratedAvailability";
        var builder = new CSharpCodeBuilder().OpenBlock($"namespace {generated}");
        AppendScopeGateAttribute(builder);
        builder.BlankLine();
        AppendScopeGateTable(builder, gates);
        builder.BlankLine();
        AppendScopeGateValidation(builder);
        builder.EndBlock();

        foreach (var gate in gates)
        {
            builder.BlankLine()
                .OpenBlock($"namespace {gate.Key}")
                .Summary("Gates everything in this namespace and beneath it.")
                .Line($"[global::{generated}.ScopeGate({CSharpCodeBuilder.StringLiteral(gate.Key)})]")
                .Line($"public sealed class {Marker} : {Engine}.AvailabilityScope;")
                .EndBlock();
        }

        return builder.ToString();
    }

    static void AppendScopeGateRegistration(CSharpCodeBuilder builder, SemanticApplicationContext context)
    {
        if (ScopeGates(context).Count != 0)
        {
            builder.Line("global::Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<global::Microsoft.Extensions.Hosting.IHostedService, ScopeGateValidation>(services);");
        }
    }

    static void AppendScopeGateAttribute(CSharpCodeBuilder builder) =>
        builder
            .Summary("Puts the gate the model declares for a namespace on the scope marker of that namespace.")
            .Line("/// <param name=\"scope\">The gated namespace.</param>")
            .Line("[global::System.AttributeUsage(global::System.AttributeTargets.Class, Inherited = false)]")
            .OpenBlock($"public sealed class ScopeGateAttribute(string scope) : global::System.Attribute, {Engine}.IAvailabilityAttribute")
            .Summary("Gets the gated namespace.")
            .Line("public string Scope { get; } = scope;")
            .BlankLine()
            .Line("/// <inheritdoc/>")
            .Line($"public {Engine}.AvailabilityTerm Term {{ get; }} = new ModelGate(ScopeGates.For(scope));")
            .BlankLine()
            .Summary("Represents a gate the model declares by name, which the availability engine evaluates as written.")
            .Line("/// <param name=\"Expression\">The gate.</param>")
            .OpenBlock($"sealed record ModelGate({Engine}.AvailabilityExpression Expression) : {Engine}.AvailabilityTerm")
            .Line("/// <inheritdoc/>")
            .Line($"public override {Engine}.AvailabilityExpression ToExpression(global::System.Func<global::System.Type, {Engine}.IAvailabilityCondition> conditions) => Expression;")
            .EndBlock()
            .EndBlock();

    static void AppendScopeGateTable(CSharpCodeBuilder builder, IReadOnlyList<SemanticAvailabilityGate> gates)
    {
        builder.Summary("The gates of the modules, features and slices of the model, by namespace.")
            .OpenBlock("static class ScopeGates")
            .Line("internal static readonly global::System.Type[] Markers =")
            .Line("[");
        foreach (var gate in gates)
        {
            builder.Line($"    typeof(global::{gate.Key}.{Marker}),");
        }

        builder.Line("];")
            .BlankLine()
            .Line($"internal static {Engine}.AvailabilityExpression For(string scope) => scope switch")
            .Line("{");
        foreach (var gate in gates)
        {
            builder.Line($"    {CSharpCodeBuilder.StringLiteral(gate.Key)} => {GateExpression(gate)},");
        }

        builder.Line("    _ => throw new global::System.InvalidOperationException($\"No gate is generated for '{scope}'.\")")
            .Line("};")
            .EndBlock();
    }

    static void AppendScopeGateValidation(CSharpCodeBuilder builder)
    {
        const string task = "global::System.Threading.Tasks.Task";
        const string token = "global::System.Threading.CancellationToken";
        builder.Summary("Stops startup when a scope marker is not discovered or does not carry its own gate, because its namespace would otherwise be open.")
            .Line("/// <param name=\"types\">The types Arc discovers the markers in.</param>")
            .OpenBlock("sealed class ScopeGateValidation(global::Cratis.Types.ITypes types) : global::Microsoft.Extensions.Hosting.IHostedLifecycleService")
            .Line("/// <inheritdoc/>")
            .OpenBlock($"public {task} StartingAsync({token} cancellationToken)")
            .OpenBlock("foreach (var marker in ScopeGates.Markers)")
            .OpenBlock("if (!global::System.Linq.Enumerable.Contains(types.All, marker))")
            .Line("throw new global::System.InvalidOperationException($\"The availability scope marker '{marker.FullName}' is not among the discovered types, so its namespace would not be gated.\");")
            .EndBlock()
            .BlankLine()
            .Line("RequireOwnGate(marker);")
            .EndBlock()
            .BlankLine()
            .Line($"return {task}.CompletedTask;")
            .EndBlock()
            .BlankLine()
            .Summary("Requires a marker to carry the gate of the namespace it is in.")
            .Line("/// <param name=\"marker\">The scope marker.</param>")
            .OpenBlock("internal static void RequireOwnGate(global::System.Type marker)")
            .Line("var gate = global::System.Reflection.CustomAttributeExtensions.GetCustomAttribute<ScopeGateAttribute>(marker, false);")
            .OpenBlock("if (gate is null || gate.Scope != marker.Namespace)")
            .Line("throw new global::System.InvalidOperationException($\"The availability scope marker '{marker.FullName}' does not carry the gate of its namespace, so the namespace would not be gated as the model declares.\");")
            .EndBlock()
            .EndBlock();
        foreach (var member in new[] { "StartAsync", "StartedAsync", "StoppingAsync", "StopAsync", "StoppedAsync" })
        {
            builder.BlankLine()
                .Line("/// <inheritdoc/>")
                .Line($"public {task} {member}({token} cancellationToken) => {task}.CompletedTask;");
        }

        builder.EndBlock();
    }
}
