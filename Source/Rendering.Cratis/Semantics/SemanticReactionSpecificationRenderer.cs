// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders one append or located redelivery through a reactor, optionally executing its returned command under its declared identity.
/// </summary>
internal static partial class SemanticReactionSpecificationRenderer
{
    internal static RenderedFile Render(SemanticSpecification specification, SemanticApplicationContext context)
    {
        var selected = SemanticSpecificationAdmission.SelectReaction(context, specification);
        var prelude = new SemanticReactionSpecificationPrelude(selected, SemanticReactionSpecification.Input(specification), specification.WhenRedelivered is null ? null : specification)
        {
            AppendIdentity = specification.GivenIdentity,
            Origin = specification
        };
        if (SemanticSpecificationAdmission.UsesRefusalScenario(specification, selected))
        {
            return RenderRefusals(specification, context, prelude, false);
        }
        if (SemanticSpecificationAdmission.UsesRecordingAppendScenario(context, specification, selected))
        {
            return RenderRefusals(specification, context, prelude, true);
        }
        if (SemanticSpecificationAdmission.UsesSettlementScenario(context, specification, selected))
        {
            return RenderRefusals(specification, context, prelude, false);
        }
        if (!selected.Trigger.Invokes.IsEmpty)
        {
            // Screenplay decision 0115: a command another slice owns is decided, so its refusal still fails, but its facts are not asserted.
            var decidedOnly = SemanticSpecificationAdmission.InvokesForeignCommand(context, specification, selected);
            return SemanticCommandSpecificationRenderer.Render(selected.Lower(specification, context), context, prelude with { DecidedOnly = decidedOnly });
        }

        return RenderProductions(specification, context, prelude);
    }

    internal static void OpenSpecificationClass(CSharpCodeBuilder builder, string behavior, SemanticCaller? caller)
    {
        builder.OpenBlock($"public class {behavior} : global::Cratis.Specifications.Specification, global::System.IDisposable");

        // The class-local marker describes the authored append fixture, not the reactor's runtime identity.
        if (caller is not null)
        {
            builder.Line($"// STAGE-REACTION-CALLER: {JsonSerializer.Serialize(caller, JsonSerializerOptions.Web)}");
        }
    }

    internal static void RenderHeader(CSharpCodeBuilder builder, SemanticReactionSpecificationPrelude prelude, SemanticApplicationContext context, string behavior)
    {
        const string defaults = "global::Cratis.Chronicle.Testing.Defaults";

        // xUnit requires a single public constructor; in-process hosts can use the factory instead.
        builder.Line($"readonly global::Cratis.Chronicle.Testing.Reactors.ReactorScenario<{ReactorType(prelude, context)}> _reactor;")
            .BlankLine()
            .ExpressionMember($"public {behavior}()", "_reactor = new()")
            .ExpressionMember($"public static {behavior} WithReactorDefaults({defaults} defaults)", "new(defaults)")
            .ExpressionMember($"{behavior}({defaults} defaults)", "_reactor = new(defaults: defaults)");
    }

    /// <summary>
    /// The recorded reactor effects as commands: a reaction with refusal branches returns an Arc command invocation wrapper, which is unwrapped to the command it carries.
    /// </summary>
    /// <param name="prelude">The selected reaction.</param>
    /// <returns>The C# expression listing what the reactor produced.</returns>
    internal static string Recorded(SemanticReactionSpecificationPrelude prelude) =>
        prelude.Selection.Trigger.Invokes.Any(invocation => !invocation.OnRefused.IsDefaultOrEmpty)
            ? $"{RecordedEffects("_reactor.Produced")}.ToList()"
            : "_reactor.Produced";

    internal static void RenderBecause(SpecificationScope scope)
    {
        var builder = scope.Builder;
        var prelude = scope.ReactionPrelude!;
        builder.Using("System.Reflection")
            .OpenBlock("async global::System.Threading.Tasks.Task Because()");
        RenderAppend(builder, prelude, scope.Context, scope.Types);
        var recorded = Recorded(prelude);
        builder.Line($"var command = {recorded}.OfType<{scope.CommandName}>().Single();")
            .Line("// Mirrors Arc's CommandSideEffectExecutor: identity comes from the reactor's own attribute.")
            .Line($"var identity = typeof({ReactorType(prelude, scope.Context)}).GetCustomAttribute<global::Cratis.Arc.Chronicle.Reactors.ExecuteCommandsAsSystemAttribute>();")
            .Line("var accessor = new global::Cratis.Arc.Authorization.CurrentPrincipalAccessor(new global::Cratis.Arc.Http.HttpRequestContextAccessor());")
            .Line("using var system = identity is null ? null : new global::Cratis.Arc.Authorization.SystemExecution(accessor).AsSystem([.. identity.Roles]);")
            .Line("_result = await _scenario.Execute(command);")
            .EndBlock().BlankLine();
        var values = new ValueScope(scope.Types, scope.Context.MemberNames, "command", "_expected_command");
        var fields = scope.Command.Properties.Where(property => !property.IsGenerated).Select(property =>
            (property, scope.Specification.When!.Values.Single(value => value.TargetProperty == property.Id).Value)).ToArray();
        RenderExpectedCollections(builder, fields, values);
        builder.Line($"[global::Xunit.FactAttribute] void should_invoke_exactly_one_command() => {recorded}.Count.ShouldEqual(1);")
            .Line($"[global::Xunit.FactAttribute] void should_invoke_the_expected_command() => ({recorded}.Single() is {scope.CommandName}).ShouldBeTrue();");
        foreach (var (property, value) in fields)
        {
            builder.Line($"[global::Xunit.FactAttribute] void should_invoke_with_{Identifiers.ToSnakeCase(property.Name)}() => ({recorded}.Single() is {scope.CommandName} command && {ValuePredicate(property, value, values)}).ShouldBeTrue();");
        }
        RenderInvocationExpectations(scope);
        builder.BlankLine();
    }

    internal static void RenderDispose(CSharpCodeBuilder builder) => builder.OpenBlock("public void Dispose()")
        .Line("_reactor.Dispose();").Line("_scenario.Dispose();").EndBlock();

    static string RecordedEffects(string effects) =>
        $"{effects}.Select(produced => produced is global::Cratis.Arc.Chronicle.Reactors.CommandInvocation invocation ? invocation.Command : produced)";

    static string ReactorType(SemanticReactionSpecificationPrelude prelude, SemanticApplicationContext context) =>
        ReactorType(prelude.Selection.Reaction, context);

    static string ReactorType(SemanticReaction reaction, SemanticApplicationContext context)
    {
        var declaring = SemanticVersionFeatures.Slices(context.Application).Single(slice =>
            !slice.Reactions.IsDefault && slice.Reactions.Any(candidate => candidate.Id == reaction.Id));

        return $"global::{SliceNaming.Namespace(context.RootNamespace, context.Slice(declaring.Id).Path)}.{Identifiers.ToPascalCase(reaction.Name)}";
    }

    static void RenderAppend(CSharpCodeBuilder builder, SemanticReactionSpecificationPrelude prelude, SemanticApplicationContext context, SemanticTypeSystem types)
    {
        if (prelude.Redelivery is { } specification)
        {
            RenderRedelivery(builder, specification, context, types);
            return;
        }
        var append = prelude.Append;
        var @event = context.Events[append.EventContract];
        var arguments = @event.Properties.Select(property => types.Value(append.Values.Single(value => value.TargetProperty == property.Id).Value, property.Type));
        var source = append.EventSource is { } identity
            ? types.EventSourceExpression(types.Value(identity.Value, identity.Type), identity.Type) : CSharpCodeBuilder.StringLiteral(SemanticSourcelessGivens.NoActionSource(prelude.Origin!));
        if (append.EventSource is null)
        {
            builder.Line("// The model has no append source; this reaction never uses the trigger destination.");
        }
        var input = $"_reactor.Given.ForEventSource({source}){SemanticSpecificationRouteRendering.Seed(append.Route, context, types)}";
        var payload = $"new {types.EventType(@event)}({string.Join(", ", arguments)})";
        builder.Line("// Given facts establish history; reactions only observe the append.");
        if (prelude.AppendIdentity is not { } auditIdentity)
        {
            builder.Line($"await {input}.Events({payload});");
        }
        else
        {
            builder.Line($"var appendedOccurrence = await {input}.History({payload});")
                .Line($"await _reactor.Redeliver(appendedOccurrence with {{ Context = appendedOccurrence.Context with {{ CausedBy = {SemanticSpecificationIdentityRendering.Identity(auditIdentity)} }} }});");
        }
    }

    static void RenderRedelivery(CSharpCodeBuilder builder, SemanticSpecification specification, SemanticApplicationContext context, SemanticTypeSystem types)
    {
        builder.Line("// History allocates original contexts without invoking any reactor or appending the inputs again.");
        foreach (var (given, index) in specification.GivenEvents.Select((given, index) => (given, index)))
        {
            var contract = context.Events[given.EventContract];
            var arguments = contract.Properties.Select(property => types.Value(given.Values.Single(value => value.TargetProperty == property.Id).Value, property.Type));
            var source = SemanticSpecificationEventSources.Expression(context, types, given, specification);
            builder.Line($"var occurrence{index} = await _reactor.Given.ForEventSource({source}){SemanticSpecificationRouteRendering.Seed(given.Route, context, types)}.History(new {types.EventType(contract)}({string.Join(", ", arguments)}));");
        }
        builder.Line($"await _reactor.Redeliver(occurrence{specification.WhenRedelivered!.Given});");
    }

    static RenderedFile RenderProductions(SemanticSpecification specification, SemanticApplicationContext context, SemanticReactionSpecificationPrelude prelude)
    {
        var located = context.DeclaringSlice(specification.Id);
        var behavior = SemanticSpecificationClassNames.Behavior(specification);
        var types = new SemanticTypeSystem(context) { SpecificationValues = new(context, specification) };
        var builder = context.SpecificationBuilder().Namespace($"{SliceNaming.Namespace(context.RootNamespace, located.Path)}.{behavior}")
            .Using("Cratis.Specifications");
        context.Docs(specification.Id).Render(builder, $"Specifies {Identifiers.ToWords(specification.Name)}.");
        OpenSpecificationClass(builder, behavior, specification.GivenCaller);
        RenderHeader(builder, prelude, context, behavior);
        builder.Line(SemanticSpecificationValuesRenderer.Declarations).BlankLine().OpenBlock("async global::System.Threading.Tasks.Task Because()");
        RenderAppend(builder, prelude, context, types);
        builder.EndBlock().BlankLine();
        RenderProductionExpectations(builder, specification, prelude, context, types);
        builder.BlankLine().Line("/// <inheritdoc/>").ExpressionMember("public void Dispose()", "_reactor.Dispose()").EndBlock();

        return new(Path.Combine([.. SliceNaming.FolderPath(located.Path), $"{behavior}.cs"]), types.SpecificationContent(builder));
    }

    static string ValuePredicate(SemanticProperty property, SemanticValue value, ValueScope scope)
    {
        var name = scope.Names.Property(property);
        var member = $"{scope.Variable}.{name}";
        if (value is SemanticNullValue) return $"{member} is null";

        return property.Type.IsCollection
            ? $"({member} is {{ }} actual{name} && actual{name}.SequenceEqual({scope.CollectionName(property)}))"
            : $"{member} == {scope.Types.Value(value, property.Type)}";
    }

    static void RenderExpectedCollections(CSharpCodeBuilder builder, IEnumerable<(SemanticProperty Property, SemanticValue Value)> fields, ValueScope scope)
    {
        foreach (var (property, value) in fields.Where(field => field.Property.Type.IsCollection && field.Value is SemanticArrayValue))
        {
            var elementType = property.Type with { IsCollection = false, IsOptional = false };
            builder.Line($"static readonly {scope.Types.Type(elementType)}[] {scope.CollectionName(property)} = {scope.Types.Value(value, property.Type)};");
        }
    }

    sealed record ValueScope(SemanticTypeSystem Types, GeneratedMemberNames Names, string Variable, string Prefix)
    {
        internal string CollectionName(SemanticProperty property) => $"{Prefix}_{Identifiers.ToSnakeCase(property.Name)}";
    }
}

/// <summary>
/// The append fixture and selected reactor that precede a command scenario.
/// </summary>
/// <param name="Selection">The statically selected reaction.</param>
/// <param name="Append">The modeled input fixture.</param>
/// <param name="Redelivery">The original specification when delivering recorded history.</param>
internal sealed record SemanticReactionSpecificationPrelude(SemanticReactionSpecification Selection, SemanticSpecificationAppend Append, SemanticSpecification? Redelivery = null)
{
    /// <summary>
    /// Gets a value indicating whether the invoked command belongs to another slice, so it is decided but its facts are not asserted.
    /// </summary>
    public bool DecidedOnly { get; init; }

    internal SemanticSpecificationIdentity? AppendIdentity { get; init; }

    /// <summary>
    /// Gets the specification the fixture belongs to, whose stated sources a sourceless append must not collide with.
    /// </summary>
    internal SemanticSpecification? Origin { get; init; }
}
