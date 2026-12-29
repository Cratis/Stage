// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders the Handle contract for generated values and command responses.
/// </summary>
/// <param name="command">The command whose result is rendered.</param>
/// <param name="context">The indexed semantic application.</param>
/// <param name="locals">The command's shared Handle name allocator.</param>
internal sealed partial class SemanticCommandResultRendering(SemanticCommand command, SemanticApplicationContext context, SemanticHandleLocals locals)
{
    // Arc refuses a compared DateTime input without an offset or Z after authorization, with the reference evaluator's message.
    const string ExplicitOffset = "[property: global::Cratis.Arc.Commands.ExplicitOffset] ";

    readonly SemanticTypeSystem _types = new(context);
    readonly SemanticCommandCompliance _compliance = new(context);

    /// <summary>
    /// Gets the command's protected decision reads.
    /// </summary>
    internal SemanticDecisionReadRendering Reads { get; } = new(command, context, locals);

    internal SemanticIdentityDetailRendering IdentityDetails { get; } = new(context, locals);

    IEnumerable<SemanticProperty> Inputs => command.Properties.Where(property => !property.IsGenerated);

    // A command that only decides still names the stream it decides for, so Arc's analyzers see a keyed command.
    SemanticProperty? DestinationProperty
    {
        get
        {
            var entries = SemanticCommandEventEntries.For(command);
            var destination = entries.IsEmpty ? null : SemanticDestinations.Of(command, entries[0]) as SemanticResolvedExpression;
            if (SemanticCommandEventEntries.IsResultV2(command))
            {
                destination = entries.Select(entry => SemanticDestinations.Of(command, entry)).OfType<SemanticResolvedExpression>().FirstOrDefault();
            }

            return command.Properties.SingleOrDefault(property => property.Id == destination?.Target) ??
                (Reads.HasReads && entries.IsEmpty && command.Response is null ? command.Properties.FirstOrDefault(property => property.IsIdentifier && !property.IsGenerated) : null);
        }
    }

    bool HasContextCalendar => SemanticCommandClockSupport.ContextMember(command) is not null;

    bool HasIdentityDetails => SemanticIdentityDetailSupport.Uses(command);

    bool HasHandlerChecks => Reads.HasReads || HasContextCalendar || HasIdentityDetails;

    bool ReturnsOnlyEvents => !HasHandlerChecks && command.Response is null && command.Properties.All(property => !property.IsGenerated);

    bool HasOccurrence => SemanticCommandClockSupport.Uses(command) || command.Produces.Any(produced => produced.Mappings.Any(mapping =>
        mapping.Source is SemanticEventContextExpression { Value: SemanticEventContextValueKind.Occurred }));

    internal static string PropertyValue(SemanticProperty property, SemanticApplicationContext? application = null) => property.IsGenerated
        ? Identifiers.EscapeKeyword(Identifiers.ToCamelCase(property.Name))
        : application?.MemberNames.Property(property) ?? Identifiers.ToPascalCase(property.Name);

    internal void RenderDeclaration(CSharpCodeBuilder builder)
    {
        var destination = DestinationProperty;
        var providesSource = destination is { IsGenerated: false };
        var marked = SemanticDateComparisonAdmission.Marked(context.Application, command);
        var amounts = SemanticCommandClockSupport.CommandAmountProperties(command);
        var parameters = string.Join(", ", Inputs.Select(property => $"{(marked.Contains(property.Id) ? ExplicitOffset : string.Empty)}{(amounts.Contains(property.Id) ? "[property: global::System.Text.Json.Serialization.JsonRequired] " : string.Empty)}{_compliance.InputAttribute(property.Type)}{_types.Type(property.Type)} {context.MemberNames.Property(property)}"));
        var name = Identifiers.ToPascalCase(command.Name);
        builder.Attribute(SemanticAuthorizationAttributes.For(command, context))
            .OpenBlock($"public record {name}({parameters}){(providesSource ? " : global::Cratis.Chronicle.Events.ICanProvideEventSourceId" : string.Empty)}");
        if (providesSource)
        {
            builder.Line("/// <inheritdoc/>")
                .ExpressionMember("public global::Cratis.Chronicle.Events.EventSourceId GetEventSourceId()", _types.EventSourceExpression(Value(destination!), destination!.Type))
                .BlankLine();
        }
    }

    internal void RenderHandle(CSharpCodeBuilder builder, Func<SemanticProducedEvent, string> wrappedEvent, Action renderEventOnly)
    {
        builder.Summary($"Handles the {Identifiers.ToPascalCase(command.Name)} command.");
        foreach (var read in command.Reads)
        {
            builder.Parameter(Reads.Scope.Local(read.Name), $"The {read.Name} decision read.");
        }
        foreach (var property in command.Properties.Where(property => property.IsGenerated))
        {
            builder.Parameter(Value(property), $"The generated {Identifiers.ToWords(property.Name)}.");
        }
        if (HasOccurrence)
        {
            builder.Parameter(locals.Name("operation"), "The command receipt context.");
        }
        if (HasContextCalendar)
        {
            builder.Parameter(locals.Name("stageCalendarZones"), "The trusted command calendar provider.");
        }
        if (HasIdentityDetails)
        {
            builder.Parameter(locals.Name("currentPrincipal"), "The current authorized Arc caller.");
        }
        builder.Returns("The modeled command outcome.");
        if (command.Produces.Any(produced => produced.When is not null))
        {
            RenderConditionalHandle(builder, wrappedEvent);
            return;
        }
        if (ReturnsOnlyEvents)
        {
            renderEventOnly();
            return;
        }
        RenderCheckedHandle(builder, HandleResult(wrappedEvent));
    }

    internal void RenderResultV2Handle(CSharpCodeBuilder builder, Func<SemanticProducedEvent, string, string?, string> wrap)
    {
        builder.Summary($"Handles the {Identifiers.ToPascalCase(command.Name)} command.");
        var events = new ResultExpression(SemanticCommandHandlerResultRendering.BatchType, $"{locals.Name("stageHandlerResult")}.Items");
        var response = Response();
        var result = response is null ? events : new ResultExpression($"({response.Type}, {events.Type})", $"({response.Value}, {events.Value})");
        RenderCheckedHandle(builder, result, () => SemanticCommandHandlerResultRendering.Prepare(builder, command, context, locals, wrap));
    }

    internal void RenderResponseType(CSharpCodeBuilder builder)
    {
        if (command.Response is not SemanticRecordCommandResponse response) return;
        var fields = response.Fields.Select(field => $"{_types.Type(field.Type)} {Identifiers.ToPascalCase(field.Name)}");
        builder.Summary($"The response from {Identifiers.ToPascalCase(command.Name)}.");
        foreach (var field in response.Fields)
        {
            builder.Parameter(Identifiers.ToPascalCase(field.Name), $"The {Identifiers.ToWords(field.Name)}.");
        }
        builder.Line($"public record {context.ResponseType(command)}({string.Join(", ", fields)});").BlankLine();
    }

    string Value(SemanticProperty property) => PropertyValue(property, context);

    string? Clock() => SemanticCommandClockSupport.Uses(command) ? locals.Name("stageClock") : null;

    string Calendar() => SemanticCommandClockRendering.Zone(context, command, locals.Name("stageCalendar"));

    string Occurrence() => Clock() is { } clock
        ? clock
        : $"global::{context.RootNamespace}.GeneratedCommands.CommandReceiptTime.OccurredAtReceipt({locals.Name("operation")})";

    void RenderCheckedHandle(CSharpCodeBuilder builder, ResultExpression result, Action? renderEvents = null)
    {
        var routing = new SemanticCommandRouteRendering(command, context, locals);
        routing.Collect();
        var routeResult = $"global::OneOf.OneOf<{result.Type}, global::Cratis.Arc.Validation.ValidationResult>";
        var valueOffset = (Reads.HasReads && command.Requirements.Any(requirement => SemanticCommandClockSupport.UsesValueOffset(requirement.Condition))) ||
            command.Produces.Any(produced => produced.When is { } condition && SemanticCommandClockSupport.UsesValueOffset(condition));
        var arithmetic = (Reads.HasReads && command.Requirements.Any(requirement => SemanticConditionArithmetic.Uses(requirement.Condition))) ||
            command.Produces.Any(produced => SemanticConditionArithmetic.Uses(produced.When));
        var checkedResult = routing.HasChecks || HasHandlerChecks || valueOffset || arithmetic;
        var parameters = Parameters();
        builder.BeginMember(parameters)
            .OpenBlock($"public {(checkedResult ? routeResult : result.Type)} Handle({string.Join(", ", parameters)})");

        // The decision is read first, so a missing view wins over every requirement; requirements then run in model order.
        if (Reads.HasReads) Reads.RenderAbsenceGuards(builder, routeResult);
        if (HasContextCalendar) RenderContextCalendar(builder, routeResult);
        if (Clock() is { } clock) builder.Line($"var {clock} = {SemanticCommandClockRendering.Instant(context, locals.Name("operation"))};");
        var catchesContract = valueOffset || arithmetic || HasIdentityDetails;
        if (catchesContract) builder.OpenBlock("try");
        if (Reads.HasReads)
        {
            foreach (var requirement in command.Requirements)
            {
                SemanticRequirementRendering.RenderGuard(builder, requirement, command, context, Reads.Scope, routeResult, Clock(), Calendar());
            }
        }
        if (routing.HasChecks) routing.RenderChecks(builder, routeResult);
        if (HasOccurrence)
        {
            builder.Line($"var {locals.Name("occurred")} = {Occurrence()};");
        }
        if (!SemanticCommandEventEntries.IsResultV2(command)) SemanticCommandHandlerRendering.Prepare(builder, command, context, locals);
        if (HasIdentityDetails) IdentityDetails.Prepare(builder);
        renderEvents?.Invoke();
        builder.Line($"return {(checkedResult ? $"{routeResult}.FromT0({result.Value})" : result.Value)};");
        if (catchesContract) builder.EndBlock();
        if (valueOffset) RenderContractCatch(builder, routeResult, "InvalidClockAmount", locals.Name("stageClockAmountError"));
        if (arithmetic) RenderContractCatch(builder, routeResult, SemanticConditionArithmetic.ErrorType, locals.Name("stageConditionArithmeticError"));
        if (HasIdentityDetails) RenderContractCatch(builder, routeResult, SemanticIdentityDetailSupport.ErrorType, locals.Name("stageIdentityDetailError"));
        builder.EndBlock().EndMember(parameters);
    }

    void RenderContractCatch(CSharpCodeBuilder builder, string result, string type, string error) =>
        builder.OpenBlock($"catch (global::{context.RootNamespace}.GeneratedCommands.{type} {error})")
            .Line($"return {result}.FromT1({error}.ToError());")
            .EndBlock();

    // V1 renders explicit concurrency scopes (Arc#3129). V2 returns an ordered wrapper batch, so it
    // instead lets Arc guard generated identifiers at enrollment, only for items the body returned.
    string[] Parameters()
    {
        var freshness = SemanticCommandEventEntries.IsResultV2(command) ? "Guarded" : "Unguarded";
        var generated = command.Properties.Where(property => property.IsGenerated).Select(property =>
            $"[global::Cratis.Arc.Commands.ModelBound.GeneratedValueAttribute({CSharpCodeBuilder.StringLiteral(property.Name)}, Freshness = global::Cratis.Arc.Commands.GeneratedValueFreshness.{freshness})] {_types.Type(property.Type)} {Value(property)}");

        return [.. Reads.Parameters().Concat(generated)
            .Concat(HasOccurrence ? [$"global::Cratis.Arc.IOperationContextAccessor {locals.Name("operation")}"] : [])
            .Concat(HasContextCalendar ? [$"{SemanticCommandClockRendering.CalendarType(context)} {locals.Name("stageCalendarZones")}"] : [])
            .Concat(HasIdentityDetails ? [IdentityDetails.Parameter] : [])];
    }

    void RenderContextCalendar(CSharpCodeBuilder builder, string result) =>
        builder.Line($"global::System.TimeZoneInfo {Calendar()};")
            .OpenBlock("try")
            .Line($"{Calendar()} = {SemanticCommandClockRendering.Resolve(context, command, locals.Name("stageCalendarZones"))};")
            .EndBlock()
            .OpenBlock($"catch ({SemanticCommandClockRendering.CalendarError(context)} error)")
            .Line($"return {result}.FromT1(global::Cratis.Arc.Validation.ValidationResult.Error(error.Message));")
            .EndBlock();

    ResultExpression HandleResult(Func<SemanticProducedEvent, string> wrappedEvent)
    {
        var events = Events(wrappedEvent);
        var response = Response();
        if (response is null) return events;
        if (command.Produces.IsEmpty) return response;

        return new($"({response.Type}, {events.Type})", $"({response.Value}, {events.Value})");
    }

    ResultExpression Events(Func<SemanticProducedEvent, string> wrappedEvent)
    {
        // A decision-only command commits nothing, yet Arc still validates the reads it declared.
        if (command.Produces.IsEmpty) return new(ConditionalEventsType, "[]");

        if (SemanticGeneratedFreshness.Destinations(command, context).Any())
        {
            return new(SemanticGeneratedFreshness.ResultType, SemanticGeneratedFreshness.Events(new(command, context, wrappedEvent, locals)));
        }

        return command.Produces.Length == 1
            ? new("global::Cratis.Chronicle.EventSequences.EventForEventSourceId", wrappedEvent(command.Produces[0]))
            : new(
                "global::System.Collections.Generic.IEnumerable<global::Cratis.Chronicle.EventSequences.EventForEventSourceId>",
                $"new global::Cratis.Chronicle.EventSequences.EventForEventSourceId[] {{ {string.Join(", ", command.Produces.Select(wrappedEvent))} }}");
    }

    ResultExpression? Response() => command.Response switch
    {
        SemanticScalarCommandResponse scalar => new(_types.Type(scalar.Type), SourceValue(scalar.Source)),
        SemanticRecordCommandResponse record => new(
            context.ResponseType(command),
            $"new {context.ResponseType(command)}({string.Join(", ", record.Fields.Select(field => SourceValue(field.Source)))})"),
        _ => null
    };

    string SourceValue(SemanticId source) => Value(command.Properties.Single(property => property.Id == source));

    sealed record ResultExpression(string Type, string Value);
}
