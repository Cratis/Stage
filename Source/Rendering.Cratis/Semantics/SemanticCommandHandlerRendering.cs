// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Owns the typed, once-per-Handle command payload boundary.</summary>
internal static class SemanticCommandHandlerRendering
{
    internal static string Suffix(SemanticCommand command) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(command.Handler!.RequirementId)))[..12];
    internal static string Method(SemanticCommand command, SemanticApplicationContext context) => context.InlineNames.HandlerBody(command);
    internal static string ContextType(SemanticCommand command, SemanticApplicationContext context) => context.InlineNames.HandlerContext(command);
    internal static string ContextParameter(SemanticCommand command, SemanticApplicationContext context) => $"{ContextType(command, context)} context";
    internal static string SnapshotPropertyType(SemanticProperty property, SemanticTypeSystem types) => types.Type(property.Type, reducerInput: true);

    internal static string ReturnType(SemanticCommand command, SemanticApplicationContext context)
    {
        var types = new SemanticTypeSystem(context);
        var events = command.Produces.Select(produced => types.EventType(context.Events[produced.EventContract])).ToArray();
        return events.Length == 1 ? events[0] : $"({string.Join(", ", events)})";
    }

    internal static void Render(CSharpCodeBuilder builder, SemanticCommand command, SemanticApplicationContext context, bool probe = false)
    {
        if (command.Handler is null) return;
        RenderContext(builder, command, context);
        var inline = SemanticCommandHandlerAdmission.DegradablePendingRequirement(command, context) is not null ? null : SemanticInlineCodeRendering.CommandBody(command, context);
        if (inline is { Refused: true }) throw UnsupportedSemanticRendering.For("command handler", string.Join(Environment.NewLine, inline.Diagnostics.Select(diagnostic => diagnostic.Message)));
        var parameters = ContextParameter(command, context);
        var v2 = SemanticCommandEventEntries.IsResultV2(command);
        if (v2)
        {
            SemanticCommandHandlerResultRendering.Render(builder, command, context, probe);
            parameters += $", {SemanticCommandHandlerResultRendering.Type(command)} result";
        }

        builder.OpenBlock($"private static {(v2 ? "void" : ReturnType(command, context))} {Method(command, context)}({parameters})");
        if (inline is null)
        {
            builder.Line(CSharpInlineLanguagePack.MissingHandlerBodyPlaceholder).EndBlock().BlankLine();
            return;
        }

        var code = context.RetainInlineInput(inline);
        if (inline.Degraded)
        {
            builder.Line(CSharpInlineLanguagePack.LanguageMismatchPlaceholder);
        }
        else
        {
            builder.Inline(code, inline.Placement, reportDegradation: diagnostic => context.InlineDiagnostics.Add(new(diagnostic.Code, Contracts.Rendering.ArtifactRenderDiagnosticSeverity.Warning, diagnostic.Message, command.Id)));
        }
        builder.EndBlock().BlankLine();
    }

    internal static void RenderContext(CSharpCodeBuilder builder, SemanticCommand command, SemanticApplicationContext context)
    {
        var types = new SemanticTypeSystem(context);
        var parameters = string.Join(", ", command.Properties.Select(property => $"{SnapshotPropertyType(property, types)} {Identifiers.EscapeKeyword(Identifiers.ToCamelCase(property.Name))}"));
        builder.OpenBlock($"private sealed class {SnapshotType(command, context)}({parameters})");
        foreach (var property in command.Properties)
        {
            builder.Line($"public {SnapshotPropertyType(property, types)} {context.MemberNames.Property(property)} {{ get; }} = {Identifiers.EscapeKeyword(Identifiers.ToCamelCase(property.Name))};");
        }
        builder.EndBlock().BlankLine()
            .OpenBlock($"private sealed class {ContextType(command, context)}({SnapshotType(command, context)} command)")
            .Line($"public {SnapshotType(command, context)} Command {{ get; }} = command;")
            .EndBlock().BlankLine();
    }

    internal static void Prepare(CSharpCodeBuilder builder, SemanticCommand command, SemanticApplicationContext context, SemanticHandleLocals locals)
    {
        if (command.Handler is null) return;
        var names = Enumerable.Range(0, command.Produces.Length).Select(index => PayloadLocal(command, index, context, locals)).ToArray();
        var target = names.Length == 1 ? names[0] : $"({string.Join(", ", names)})";
        builder.Line($"var {target} = {Call(command, context)};");
    }

    /// <summary>Renders the call that runs the authored handler body against the command snapshot.</summary>
    /// <param name="command">Command owning the payload handler.</param>
    /// <param name="context">Semantic application and generated type context.</param>
    /// <returns>The call expression.</returns>
    internal static string Call(SemanticCommand command, SemanticApplicationContext context) => $"{Method(command, context)}({Snapshot(command, context)})";

    internal static string Snapshot(SemanticCommand command, SemanticApplicationContext context)
    {
        var values = command.Properties.Select(property =>
        {
            var value = SemanticCommandResultRendering.PropertyValue(property, context);
            if (!property.Type.IsCollection) return value;
            var snapshot = $"global::System.Collections.Immutable.ImmutableArray.ToImmutableArray({value})";
            if (property.Type.IsOptional) return $"{value} is null ? null : {snapshot}";
            return SemanticCommandEventEntries.IsResultV2(command) ? $"{value} is null ? [] : {snapshot}" : snapshot;
        });
        return $"new {ContextType(command, context)}(new {SnapshotType(command, context)}({string.Join(", ", values)}))";
    }

    internal static string Payload(SemanticCommand command, SemanticProducedEvent produced, SemanticApplicationContext context, SemanticHandleLocals locals)
    {
        // Productions have positional meaning even when their event type and mappings are equal.
        var index = Enumerable.Range(0, command.Produces.Length).Single(index => ReferenceEquals(command.Produces[index], produced));
        return PayloadLocal(command, index, context, locals);
    }

    internal static string SnapshotType(SemanticCommand command, SemanticApplicationContext context) => context.InlineNames.HandlerCommand(command);

    static string PayloadLocal(SemanticCommand command, int index, SemanticApplicationContext context, SemanticHandleLocals locals) =>
        Identifiers.EscapeKeyword(locals.Production(index, Identifiers.ToCamelCase(context.Events[command.Produces[index].EventContract].Name)));
}
