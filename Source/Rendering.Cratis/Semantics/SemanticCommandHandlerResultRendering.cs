// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Renders the typed accumulator for result contract v2.</summary>
internal static class SemanticCommandHandlerResultRendering
{
    internal const string WrapperType = "global::Cratis.Chronicle.EventSequences.EventForEventSourceId";
    internal const string BatchType = $"global::System.Collections.Generic.IEnumerable<{WrapperType}>";
    const string Violation = "HandlerResultContractViolation";

    internal static string Type(SemanticCommand command) => $"HandlerResult_{SemanticCommandHandlerRendering.Suffix(command)}";

    internal static string AddSignature(SemanticProducedEvent entry, SemanticCommand command, SemanticApplicationContext context) =>
        $"Add({Parameters(entry, command, context, new(context))})";

    internal static void Render(CSharpCodeBuilder builder, SemanticCommand command, SemanticApplicationContext context, bool probe)
    {
        var types = new SemanticTypeSystem(context);
        var entries = SemanticCommandEventEntries.For(command);
        var wrapper = probe ? "object" : WrapperType;
        var hasOneOf = entries.Any(entry => entry.Destination is SemanticOneOfExpression);
        var parameters = entries.Select((entry, index) => $"global::System.Func<{Parameters(entry, command, context, types, names: false)}, {wrapper}> wrap{index}");
        if (hasOneOf) parameters = parameters.Prepend(SemanticCommandHandlerRendering.ContextParameter(command, context));
        builder.OpenBlock($"private sealed class {Type(command)}({string.Join(", ", parameters)})")
            .Line($"readonly global::System.Collections.Generic.List<{wrapper}> _items = [];")
            .Line($"{Violation}? _fault;")
            .BlankLine()
            .ExpressionMember($"public global::System.Collections.Generic.IEnumerable<{wrapper}> Items", "_fault is null ? _items.ToArray() : throw _fault")
            .BlankLine();
        foreach (var (entry, index) in entries.Select((entry, index) => (entry, index)))
        {
            RenderAdd(builder, command, context, entry, index, types);
        }

        builder.Attribute("global::System.Diagnostics.CodeAnalysis.DoesNotReturn").OpenBlock("void Violate(string reason)")
            .Line($"_fault ??= new {Violation}($\"Invalid handler result item {{_items.Count}}: {{reason}}\");")
            .Line("throw _fault;")
            .EndBlock().EndBlock().BlankLine()
            .Line($"private sealed class {Violation}(string message) : global::System.InvalidOperationException(message);").BlankLine();
    }

    internal static void Prepare(
        CSharpCodeBuilder builder,
        SemanticCommand command,
        SemanticApplicationContext context,
        SemanticHandleLocals locals,
        Func<SemanticProducedEvent, string, string?, string> wrap)
    {
        var entries = SemanticCommandEventEntries.For(command);
        var snapshot = locals.Name("stageHandlerContext");
        var result = locals.Name("stageHandlerResult");
        var payload = locals.Name("stageHandlerPayload");
        var destination = locals.Name("stageHandlerDestination");
        var arguments = entries.Select(entry => entry.Destination is SemanticOneOfExpression
            ? $"({destination}, {payload}) => {wrap(entry, payload, destination)}"
            : $"{payload} => {wrap(entry, payload, null)}");
        if (entries.Any(entry => entry.Destination is SemanticOneOfExpression)) arguments = arguments.Prepend(snapshot);
        builder.OpenBlock("if (global::Cratis.Arc.Commands.CommandDecisionPolicy.ReadProtection != global::Cratis.Arc.Commands.ReadProtectionMode.On)")
            .Line($"throw new {Violation}(\"Handler result contract v2 requires effective read protection On to append events in body order.\");")
            .EndBlock()
            .Line($"var {snapshot} = {SemanticCommandHandlerRendering.Snapshot(command, context)};")
            .Line($"var {result} = new {Type(command)}({string.Join(", ", arguments)});")
            .Line($"{SemanticCommandHandlerRendering.Method(command, context)}({snapshot}, {result});");
    }

    static void RenderAdd(CSharpCodeBuilder builder, SemanticCommand command, SemanticApplicationContext context, SemanticProducedEvent entry, int index, SemanticTypeSystem types)
    {
        builder.OpenBlock($"public void Add({Parameters(entry, command, context, types)})")
            .OpenBlock("if (_items.Count >= 1000)")
            .Line("Violate(\"The maximum of 1000 events has been exceeded.\");")
            .EndBlock()
            .OpenBlock("if (@event is null)")
            .Line("Violate(\"The event payload must not be null.\");")
            .EndBlock();
        if (entry.Destination is SemanticOneOfExpression oneOf)
        {
            var collection = context.MemberNames.Property(SemanticDestinations.Collection(command, oneOf));
            builder.OpenBlock($"if (context.Command.{collection} is not {{ IsDefaultOrEmpty: false }} allowed || !allowed.Contains(destination))")
                .Line("Violate(\"The destination is not in the command collection snapshot.\");")
                .EndBlock();
        }

        var args = entry.Destination is SemanticOneOfExpression ? "destination, @event" : "@event";
        builder.Line($"_items.Add(wrap{index}({args}));").EndBlock().BlankLine();
    }

    static string Parameters(SemanticProducedEvent entry, SemanticCommand command, SemanticApplicationContext context, SemanticTypeSystem types, bool names = true)
    {
        var payload = types.EventType(context.Events[entry.EventContract]) + (names ? " @event" : string.Empty);
        if (entry.Destination is not SemanticOneOfExpression oneOf) return payload;
        var destination = types.Type(SemanticDestinations.Element(SemanticDestinations.Collection(command, oneOf)));
        return $"{destination}{(names ? " destination" : string.Empty)}, {payload}";
    }
}
