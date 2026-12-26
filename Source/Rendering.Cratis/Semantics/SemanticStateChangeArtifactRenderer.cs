// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics.Projections;
using Cratis.Stage.Rendering.Cratis.Semantics.Validation;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders the admitted state-change ESM capability as Cratis model-bound source.
/// </summary>
internal static class SemanticStateChangeArtifactRenderer
{
    // The source model owns this event schema and explicitly permits this field to be absent.
    const string OmitAbsentIdentityDetail = "[property: global::System.Text.Json.Serialization.JsonIgnore(Condition = global::System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull), global::System.Diagnostics.CodeAnalysis.SuppressMessage(\"Usage\", \"CHR0012\", Justification = \"The modeled identity detail can be absent for this caller.\")] ";

    /// <summary>
    /// Renders one state-change slice.
    /// </summary>
    /// <param name="located">The located semantic slice.</param>
    /// <param name="context">The indexed semantic application.</param>
    /// <returns>The generated slice source.</returns>
    public static RenderedFile Render(LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        var builder = context.CodeBuilder().Namespace(SliceNaming.Namespace(context.RootNamespace, located.Path));
        Configure(builder, located, context, useOriginTypes: true);
        RenderMembers(builder, located, context);
        var path = Path.Combine([.. SliceNaming.FolderPath(located.Path), SliceNaming.FileName(located.Slice.Name)]);
        return new(path, builder.ToString())
        {
            Sources = [located.Slice.Id, .. located.Slice.Commands.Select(_ => _.Id), .. located.Slice.Events.Select(_ => _.Id)]
        };
    }

    internal static void Configure(CSharpCodeBuilder builder, LocatedSemanticSlice located, SemanticApplicationContext context, bool useOriginTypes = false)
    {
        var ownNamespace = SliceNaming.Namespace(context.RootNamespace, located.Path);
        builder.Using("Cratis.Arc.Authorization")
            .Using("Cratis.Arc.Commands.ModelBound")
            .Using("Cratis.Arc.Validation")
            .Using("Cratis.Chronicle.Events");
        if (located.Slice.Commands.Any(command => NeedsEventSequenceUsing(command, context)))
        {
            builder.Using("Cratis.Chronicle.EventSequences");
        }
        if (NeedsCommon(located, context, useOriginTypes))
        {
            builder.Using(context.CommonNamespace);
        }

        foreach (var eventContract in located.Slice.Commands.SelectMany(command => SemanticCommandEventEntries.For(command)).Select(_ => context.Events[_.EventContract]))
        {
            var eventNamespace = SliceNaming.Namespace(context.RootNamespace, context.DeclaringSlice(eventContract.Id).Path);
            if (!string.Equals(ownNamespace, eventNamespace, StringComparison.Ordinal))
            {
                builder.Using(eventNamespace);
            }
        }
    }

    internal static void RenderEvent(CSharpCodeBuilder builder, SemanticEventContract @event, SemanticTypeSystem types, SemanticApplicationContext context)
    {
        var name = Identifiers.ToPascalCase(@event.Name);
        var optionalDetails = SemanticIdentityDetailRendering.OptionalTargets(context, @event.Id);
        var parameters = string.Join(", ", @event.Properties.Select(property =>
            $"{(optionalDetails.Contains(property.Id) ? OmitAbsentIdentityDetail : string.Empty)}{types.Type(property.Type, ReducerCollection(@event, property, context))} {Identifiers.ToPascalCase(property.Name)}"));
        if (optionalDetails.Count > 0)
        {
            builder.Line("#pragma warning disable CHR0012 // The model declares an identity detail the caller may not have.");
        }

        context.Docs(@event.Id).Render(builder, $"Records that {Identifiers.ToWords(@event.Name)}.")
             .Parameters(@event.Properties)
            .Attribute(@event.StoredName is { } stored
                ? $"global::Cratis.Chronicle.Events.EventTypeAttribute({CSharpCodeBuilder.StringLiteral(stored)})"
                : "global::Cratis.Chronicle.Events.EventTypeAttribute");

        // An own public event carries no attribute: it lives in the contracts project, whose assembly names the event store.
        if (@event.Origin is { } origin)
        {
            builder.Attribute($"global::Cratis.Chronicle.Events.EventStoreAttribute({CSharpCodeBuilder.StringLiteral(origin)})");
        }

        // A product a projection adds (ESM v29) is a member the event carries: Chronicle's Add takes one event property.
        var products = SemanticProjectionProducts.For(@event, context);
        if (products.Count == 0)
        {
            builder.Line($"public record {name}({parameters});");
        }
        else
        {
            builder.OpenBlock($"public record {name}({parameters})");
            foreach (var product in products)
            {
                builder.Line(SemanticProjectionProductRendering.Declaration(product, types));
            }

            builder.EndBlock();
        }

        if (optionalDetails.Count > 0)
        {
            builder.Line("#pragma warning restore CHR0012");
        }

        builder.BlankLine();
    }

    internal static void RenderMembers(CSharpCodeBuilder builder, LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        var types = new SemanticTypeSystem(context);
        foreach (var command in located.Slice.Commands)
        {
            RenderCommand(builder, command, context, types);
        }
        var eventTypes = new SemanticTypeSystem(context) { UseOriginTypes = true };
        foreach (var declaredEvent in located.Slice.Events.Where(context.RendersEventLocally))
        {
            RenderEvent(builder, declaredEvent, eventTypes, context);
        }
        foreach (var command in located.Slice.Commands)
        {
            RenderValidator(builder, command, context);
        }
    }

    internal static bool NeedsCommon(LocatedSemanticSlice located, SemanticApplicationContext context, bool useOriginTypes) =>
        located.Slice.Commands.SelectMany(command => command.Properties)
            .Concat(located.Slice.Events.Where(context.RendersEventLocally).SelectMany(@event => @event.Properties))
            .Any(property => SemanticTypeSystem.DeclarationNeedsCommon(property.Type) &&
                (!useOriginTypes || !context.ImportedSharedTypes.ContainsKey(property.Type.Target)));

    static bool NeedsEventSequenceUsing(SemanticCommand command, SemanticApplicationContext context) =>
        command.Produces.Length > 1 || command.Produces.Any(produced =>
            produced.Mappings.Any(mapping => mapping.Source is SemanticEventContextExpression { Value: SemanticEventContextValueKind.Occurred }) ||
            !produced.Tags.IsEmpty || !context.Events[produced.EventContract].Tags.IsEmpty);

    static void RenderCommand(
        CSharpCodeBuilder builder,
        SemanticCommand command,
        SemanticApplicationContext context,
        SemanticTypeSystem types)
    {
        var locals = new SemanticHandleLocals(command);
        var results = new SemanticCommandResultRendering(command, context, locals);

        var severities = command.Validations.Select(rule => rule.Severity)
            .Concat(context.DeniedOperations.ContainsKey(command.Id) ? [SemanticValidationSeverity.Error] : [])
            .Concat(command.CodeValidations.Select(_ => SemanticValidationSeverity.Error))
            .Concat(SemanticCommandClockSupport.ContextMember(command) is not null ? [SemanticValidationSeverity.Error] : [])
            .Concat(SemanticIdentityDetailSupport.Uses(command) ? [SemanticValidationSeverity.Error] : [])
            .Concat(command.Requirements.Select(requirement => requirement.Severity))
            .Concat(command.Properties.SelectMany(property => ReferencedValidations(property.Type, context, []).Select(rule => rule.Severity)))
            .ToArray();
        context.Docs(command.Id).Render(builder, $"Represents the {Identifiers.ToPascalCase(command.Name)} command.")
            .Parameters(command.Properties.Where(property => !property.IsGenerated), context)
            .Attribute("global::Cratis.Arc.Commands.ModelBound.CommandAttribute");
        if (command.Route is { } route)
        {
            var source = context.Application.EventSources.Single(source => source.Id == route.Source);
            var stream = source.Streams.Single(stream => stream.Id == route.Stream);
            builder.Attribute($"global::Cratis.Arc.Chronicle.Commands.EventSourceAttribute<global::{SemanticEventSourceArtifactRenderer.Namespace(context)}.{SemanticEventSourceArtifactRenderer.ClassName(source)}>({SemanticEventSourceArtifactRenderer.StreamReference(source, stream, context)})");
        }
        if (severities.Length > 0)
        {
            // Screenplay rejects every validation failure; a caller must not loosen the modeled floor.
            // Keep this even for Error-only rules: Arc lets an unattributed caller allow errors, and
            // only attributed commands block Arc's Unknown severity (which Screenplay cannot model).
            var floor = severities.All(severity => severity == SemanticValidationSeverity.Error) ? "Error" : "Information";
            builder.Attribute($"global::Cratis.Arc.Commands.ModelBound.BlockOnValidationSeverityAttribute(global::Cratis.Arc.Validation.ValidationResultSeverity.{floor})");
        }

        results.RenderDeclaration(builder);
        var hasOccurrence = SemanticCommandClockSupport.Uses(command) || command.Produces.Any(produced => produced.Mappings.Any(mapping =>
            mapping.Source is SemanticEventContextExpression { Value: SemanticEventContextValueKind.Occurred }));
        var hasTags = command.Produces.Any(produced => !produced.Tags.IsEmpty || !context.Events[produced.EventContract].Tags.IsEmpty);
        var routing = new SemanticCommandRouteRendering(command, context, locals);
        routing.Collect();
        var streamId = routing.StreamId();
        string EventValue(SemanticProducedEvent produced)
        {
            if (command.Handler is not null) return SemanticCommandHandlerRendering.Payload(command, produced, context, locals);
            var @event = context.Events[produced.EventContract];
            var arguments = @event.Properties.Select(property =>
            {
                var mapping = produced.Mappings.Single(_ => _.TargetProperty == property.Id);
                if (mapping.Source is SemanticEventContextExpression) return locals.Name("occurred");
                if (mapping.Source is SemanticClockExpression clock)
                {
                    var clockValue = SemanticCommandClockRendering.Operand(clock.Operand, locals.Name("occurred"), SemanticCommandClockRendering.Zone(context, command, locals.Name("stageCalendar")));
                    return property.Type.Kind == SemanticTypeReferenceKind.Concept ? $"new {types.Type(property.Type with { IsOptional = false })}({clockValue})" : clockValue;
                }
                if (mapping.Source is SemanticIdentityDetailExpression detail) return results.IdentityDetails.Map(detail, property.Type, types);
                if (mapping.Source is SemanticValueExpression value) return types.Value(value.Value, property.Type);
                if (mapping.Source is SemanticReadPathExpression readPath) return results.Reads.ReadPath(readPath);
                var commandProperty = command.Properties.Single(_ => _.Id == ((SemanticResolvedExpression)mapping.Source).Target);
                string? supplied = null;
                if (SemanticPresenceTests.Narrows(produced, mapping.Source))
                {
                    supplied = results.SuppliedValue(produced, commandProperty);
                    commandProperty = commandProperty with { Type = commandProperty.Type with { IsOptional = false } };
                }
                var expression = EventPropertyValue(commandProperty, property, context, supplied);
                return ReducerCollection(@event, property, context) ? ImmutableSnapshot(expression, commandProperty.Type.IsOptional) : expression;
            });
            return $"new {types.EventType(@event)}({string.Join(", ", arguments)})";
        }

        List<string> Metadata(SemanticProducedEvent produced)
        {
            var @event = context.Events[produced.EventContract];
            var tags = @event.Tags.Concat(produced.Tags).ToArray();
            var metadata = new List<string>();
            if (produced.Route is not null)
            {
                metadata.AddRange(routing.Override(produced, SemanticCommandEventEntries.For(command).Select((candidate, position) => (candidate, position)).First(item => ReferenceEquals(item.candidate, produced)).position));
            }
            else if (streamId is not null)
            {
                metadata.Add($"EventStreamId = {streamId}");
            }
            if (hasOccurrence)
            {
                metadata.Add($"Occurred = {locals.Name("occurred")}");
            }

            if (tags.Length > 0)
            {
                metadata.Add($"Tags = [{string.Join(", ", tags.Select(tag => System.Text.Json.JsonSerializer.Serialize(tag)))}]");
            }

            return metadata;
        }

        string Wrap(SemanticProducedEvent produced, string payload, string? chosenDestination = null)
        {
            var (destination, type) = SemanticDestinations.Of(command, produced) switch
            {
                SemanticOneOfExpression oneOf => (chosenDestination!, SemanticDestinations.Element(SemanticDestinations.Collection(command, oneOf))),
                SemanticResolvedExpression target => CommandDestination(command.Properties.Single(property => property.Id == target.Target)),
                _ => throw UnsupportedSemanticRendering.For("command event destination", command.Name)
            };
            var metadata = Metadata(produced);
            var wrapper = $"new global::Cratis.Chronicle.EventSequences.EventForEventSourceId({types.EventSourceExpression(destination, type)}, {payload})";
            return metadata.Count == 0 ? wrapper : $"{wrapper} {{ {string.Join(", ", metadata)} }}";
        }

        (string Value, SemanticTypeReference Type) CommandDestination(SemanticProperty property) =>
            (SemanticCommandResultRendering.PropertyValue(property, context), property.Type);

        string WrappedEvent(SemanticProducedEvent produced) => Wrap(produced, EventValue(produced));

        if (SemanticCommandEventEntries.IsResultV2(command))
        {
            results.RenderResultV2Handle(builder, Wrap);
        }
        else
        {
            RenderV1Handle();
        }

        SemanticCommandHandlerRendering.Render(builder, command, context);
        builder.EndBlock().BlankLine();
        results.RenderResponseType(builder);

        void RenderV1Handle() => results.RenderHandle(builder, WrappedEvent, () =>
        {
            if (routing.HasChecks)
            {
                var eventResult = command.Produces.Length == 1 ? "global::Cratis.Chronicle.EventSequences.EventForEventSourceId" : "global::System.Collections.Generic.IEnumerable<global::Cratis.Chronicle.EventSequences.EventForEventSourceId>";
                var result = $"global::OneOf.OneOf<{eventResult}, global::Cratis.Arc.Validation.ValidationResult>";
                builder.OpenBlock($"public {result} Handle({(hasOccurrence ? $"global::Cratis.Arc.IOperationContextAccessor {locals.Name("operation")}" : string.Empty)})");
                routing.RenderChecks(builder, result);
                SemanticCommandHandlerRendering.Prepare(builder, command, context, locals);
                if (hasOccurrence)
                {
                    builder.Line($"var {locals.Name("occurred")} = {SemanticCommandClockRendering.Occurrence(context, command, locals.Name("operation"))};");
                }
                var events = command.Produces.Length == 1 ? WrappedEvent(command.Produces[0]) : $"new global::Cratis.Chronicle.EventSequences.EventForEventSourceId[] {{ {string.Join(", ", command.Produces.Select(WrappedEvent))} }}";
                builder.Line($"return {result}.FromT0({events});").EndBlock();
            }
            else if (command.Handler is not null)
            {
                var bare = command.Produces.Length == 1 && !hasOccurrence && !hasTags && streamId is null && !routing.HasOverrides;
                new SemanticCommandHandlerHandleRendering(command, context, locals, hasOccurrence).Render(builder, bare, EventValue, WrappedEvent);
            }
            else if (command.Produces.Length == 1 && !hasOccurrence && !hasTags && streamId is null && !routing.HasOverrides)
            {
                var @event = context.Events[command.Produces[0].EventContract];
                var arguments = @event.Properties.Select(property =>
                {
                    var mapping = command.Produces[0].Mappings.Single(_ => _.TargetProperty == property.Id);
                    if (mapping.Source is SemanticValueExpression value) return types.Value(value.Value, property.Type);
                    var source = (SemanticResolvedExpression)mapping.Source;
                    var commandProperty = command.Properties.Single(_ => _.Id == source.Target);
                    var expression = EventPropertyValue(commandProperty, property, context);
                    return ReducerCollection(@event, property, context) ? ImmutableSnapshot(expression, commandProperty.Type.IsOptional) : expression;
                });
                builder.ExpressionMember($"public {types.EventType(@event)} Handle()", $"new({string.Join(", ", arguments)})");
            }
            else if (!hasOccurrence)
            {
                var events = command.Produces.Select(WrappedEvent);
                if (command.Produces.Length == 1)
                {
                    builder.ExpressionMember("public global::Cratis.Chronicle.EventSequences.EventForEventSourceId Handle()", events.Single());
                }
                else
                {
                    builder.ExpressionMember("public global::System.Collections.Generic.IEnumerable<global::Cratis.Chronicle.EventSequences.EventForEventSourceId> Handle()", $"[{string.Join(", ", events)}]");
                }
            }
            else
            {
                var result = command.Produces.Length == 1 ? "global::Cratis.Chronicle.EventSequences.EventForEventSourceId" : "global::System.Collections.Generic.IEnumerable<global::Cratis.Chronicle.EventSequences.EventForEventSourceId>";

                // Clock commands preserve the reference instant; other commands keep their normalized receipt.
                builder.OpenBlock($"public {result} Handle(global::Cratis.Arc.IOperationContextAccessor {locals.Name("operation")})")
                    .Line($"var {locals.Name("occurred")} = {SemanticCommandClockRendering.Occurrence(context, command, locals.Name("operation"))};")
                    .Line($"return {(command.Produces.Length == 1 ? WrappedEvent(command.Produces[0]) : $"[{string.Join(", ", command.Produces.Select(WrappedEvent))}]")};")
                    .EndBlock();
            }
        });
    }

    static string EventPropertyValue(SemanticProperty source, SemanticProperty target, SemanticApplicationContext context, string? supplied = null)
    {
        var expression = supplied ?? SemanticCommandResultRendering.PropertyValue(source, context);
        if (source.Type is not { Kind: SemanticTypeReferenceKind.Concept, IsOptional: false, IsCollection: false } ||
            target.Type is not { Kind: SemanticTypeReferenceKind.Concept, IsOptional: false, IsCollection: false })
        {
            return expression;
        }

        if (source.Type.Target == target.Type.Target)
        {
            return expression;
        }

        var sourceConcept = context.Concepts[source.Type.Target];
        var targetConcept = context.Concepts[target.Type.Target];
        if (!sourceConcept.Values.IsEmpty || !targetConcept.Values.IsEmpty)
        {
            return expression;
        }

        return CompatibleConceptValue(sourceConcept, targetConcept, expression);
    }

    static string CompatibleConceptValue(SemanticConcept sourceConcept, SemanticConcept targetConcept, string expression)
    {
        var compatible = sourceConcept.Primitive == targetConcept.Primitive ||
            (sourceConcept.Primitive, targetConcept.Primitive) is (SemanticPrimitiveType.WholeNumber, SemanticPrimitiveType.DecimalNumber);
        return compatible ? $"new {Identifiers.ToPascalCase(targetConcept.Name)}({expression}.Value)" : expression;
    }

    static IEnumerable<SemanticValidationRule> ReferencedValidations(
        SemanticTypeReference type,
        SemanticApplicationContext context,
        HashSet<SemanticId> visited)
    {
        if (type.Kind == SemanticTypeReferenceKind.Concept && context.Concepts.TryGetValue(type.Target, out var concept))
        {
            return concept.Validations;
        }

        if (type.Kind == SemanticTypeReferenceKind.CompositeType && visited.Add(type.Target) &&
            context.Types.TryGetValue(type.Target, out var composite))
        {
            return composite.Properties.SelectMany(property => ReferencedValidations(property.Type, context, visited));
        }

        return [];
    }

    static bool ReducerCollection(SemanticEventContract @event, SemanticProperty property, SemanticApplicationContext context) =>
        property.Type.IsCollection && context.Reducers.Any(reducer => reducer.Transitions.Any(transition => transition.EventContract == @event.Id));

    static string ImmutableSnapshot(string expression, bool optional)
    {
        var snapshot = $"global::System.Collections.Immutable.ImmutableArray.ToImmutableArray({expression})";
        return optional ? $"{expression} is null ? null : {snapshot}" : snapshot;
    }

    static void RenderValidator(CSharpCodeBuilder builder, SemanticCommand command, SemanticApplicationContext context)
    {
        var constrained = context.Constraints.Select(_ => _.Constraint)
            .Where(constraint => constraint.Kind == SemanticConstraintKind.UniquePropertyValue)
            .SelectMany(constraint => constraint.Targets)
            .SelectMany(target => command.Produces.Where(produced => produced.EventContract == target.EventContract)
                .SelectMany(produced => produced.Mappings.Where(mapping => target.Properties.Contains(mapping.TargetProperty) && !SemanticPresenceTests.Narrows(produced, mapping.Source))))
            .Select(mapping => mapping.Source).OfType<SemanticResolvedExpression>().Select(source => source.Target).Distinct()
            .Where(id => !command.Properties.Any(property => property.Id == id && property.IsGenerated) &&
                !command.Validations.Any(rule => rule.Property == id && rule.Kind == SemanticValidationRuleKind.NotEmpty))
            .ToArray();

        // A protected command evaluates its requirements inside Handle, with the decision reads, not in the parameterless validator.
        var requirements = command.Reads.IsDefaultOrEmpty ? command.Requirements : [];
        if (!RequiresValidator(command, context, !requirements.IsEmpty, constrained.Length != 0))
        {
            return;
        }

        var commandName = Identifiers.ToPascalCase(command.Name);
        builder.Summary($"Validates {Identifiers.ToWords(command.Name)}.")
            .OpenBlock($"public class {commandName}Validator : global::Cratis.Arc.Commands.CommandValidator<{commandName}>");
        var hasContextCalendar = SemanticCommandClockSupport.ContextMember(command) is not null;
        var dependencies = new List<string>();
        if (SemanticCommandClockSupport.Uses(command)) dependencies.Add("global::Cratis.Arc.IOperationContextAccessor operation");
        if (hasContextCalendar)
        {
            var calendarType = SemanticCommandClockRendering.CalendarType(context);
            builder.Line($"readonly {calendarType} _calendarZones;").BlankLine();
            dependencies.Add($"{calendarType} calendarZones");
        }
        SemanticValidationRendering.RenderMatchFields(builder, command.Validations, commandName);
        builder.Summary($"Initializes validation rules for {commandName}.");
        if (hasContextCalendar && SemanticCommandClockSupport.Uses(command)) builder.Parameter("operation", "The command receipt context.");
        if (hasContextCalendar) builder.Parameter("calendarZones", "The trusted command calendar provider.");
        builder.OpenBlock($"public {commandName}Validator({string.Join(", ", dependencies)})");
        if (hasContextCalendar) builder.Line("_calendarZones = calendarZones;");
        if (SemanticCommandClockSupport.Uses(command))
        {
            SemanticCommandClockRendering.RenderValidationReceipt(builder, context);
        }
        if (context.DeniedOperations.TryGetValue(command.Id, out var denial))
        {
            builder.Line($"RuleFor(_ => _).Must(_ => false).WithMessage({CSharpCodeBuilder.StringLiteral(SemanticDeniedValidations.Message(command, denial))});");
        }
        var hasBodies = !command.CodeValidations.IsEmpty;
        foreach (var rule in command.Validations)
        {
            hasBodies |= RenderValidation(builder, command, context, rule);
        }

        RenderInlineConceptRules(builder, command, context);

        foreach (var validation in command.CodeValidations)
        {
            SemanticValidationContextRuntime.RenderIterator(builder, context, validation.RequirementId, command.Id);
        }

        foreach (var id in constrained)
        {
            var property = command.Properties.Single(candidate => candidate.Id == id);
            builder.Line($"RuleFor(_ => _.{context.MemberNames.Property(property)}).NotNull().WithMessage(\"A constrained value is required.\");");
        }

        foreach (var requirement in requirements)
        {
            var clock = SemanticCommandClockSupport.Uses(command) ? SemanticCommandClockRendering.ValidationInstant(context) : null;
            SemanticRequirementRendering.Render(builder, requirement, command, context, clock);
        }

        builder.EndBlock();
        if (hasContextCalendar) SemanticCommandClockRendering.RenderCalendarValidation(builder, context, command, commandName);
        var contractErrors = new List<string>();
        if (command.Validations.Any(rule => rule.ClockOperand?.AmountFrom is not null) || requirements.Any(requirement => SemanticCommandClockSupport.UsesValueOffset(requirement.Condition)))
        {
            contractErrors.Add("InvalidClockAmount");
        }
        if (requirements.Any(requirement => SemanticConditionArithmetic.Uses(requirement.Condition)))
        {
            contractErrors.Add(SemanticConditionArithmetic.ErrorType);
        }
        if (contractErrors.Count > 0) SemanticClockValueOffsetRendering.RenderValidationOverride(builder, context, commandName, contractErrors);
        builder.EndBlock();
        if (hasBodies) SemanticValidationContextRuntime.RenderOwnerBodies(builder, context, command.Id);
    }

    static bool RenderValidation(CSharpCodeBuilder builder, SemanticCommand command, SemanticApplicationContext context, SemanticValidationRule rule)
    {
        var property = command.Properties.Single(_ => _.Id == rule.Property);
        if (SemanticValidationContextRuntime.IsBody(rule))
        {
            SemanticValidationContextRuntime.RenderRule(builder, context, rule, command.Id, property);
            return true;
        }
        if (rule.ClockOperand is not null)
        {
            SemanticCommandClockValidationRendering.Render(builder, rule, command, context);
            return false;
        }
        var primitive = SemanticValidationRendering.UnderlyingPrimitive(property.Type, context);
        var wrapped = property.Type.Kind == SemanticTypeReferenceKind.Concept;
        SemanticValidationRendering.Render(builder, rule, property.Name, primitive, property.Type.IsCollection, false, wrapped, property.Type.IsOptional, context.RootNamespace, CommandConceptRendering(rule, property, context), generatedMember: context.MemberNames.Property(property));
        return false;
    }

    static bool RequiresValidator(SemanticCommand command, SemanticApplicationContext context, bool hasRequirements, bool hasConstraints) =>
        !command.Validations.IsEmpty || !command.CodeValidations.IsEmpty || hasRequirements || hasConstraints ||
        context.DeniedOperations.ContainsKey(command.Id) || SemanticCommandClockSupport.Uses(command) ||
        SemanticCommandClockSupport.ContextMember(command) is not null;

    static void RenderInlineConceptRules(CSharpCodeBuilder builder, SemanticCommand command, SemanticApplicationContext context)
    {
        if (command.Requirements.IsEmpty) return;
        if (!command.Reads.IsEmpty) return;
        if (!command.CodeValidations.IsEmpty) return;

        var types = new SemanticTypeSystem(context, builder);
        foreach (var (property, concept) in InlineProperties())
        {
            var member = context.MemberNames.Property(property);
            builder.Line($"RuleFor(_ => _.{member}{(property.Type.IsOptional ? "!" : string.Empty)}).IgnoreConceptRules();");
            foreach (var rule in concept.Validations)
            {
                var rendering = CommandConceptRendering(rule, property, context);
                rendering = rendering with { OptionalType = rendering.OptionalType is null ? null : types.Type(property.Type) };
                SemanticValidationRendering.Render(
                    builder,
                    rule,
                    property.Name,
                    concept.Primitive,
                    false,
                    false,
                    wrapped: true,
                    optional: property.Type.IsOptional,
                    rootNamespace: context.RootNamespace,
                    conceptRendering: rendering,
                    typeBuilder: builder,
                    generatedMember: member,
                    conceptMessage: true);
            }
        }

        IEnumerable<(SemanticProperty Property, SemanticConcept Concept)> InlineProperties() =>
            from property in command.Properties
            where !property.IsGenerated && property.Type is { Kind: SemanticTypeReferenceKind.Concept, IsCollection: false }
            let concept = context.Concepts[property.Type.Target]
            where !concept.Validations.IsEmpty &&
                concept.Values.IsEmpty &&
                concept.Primitive is not (SemanticPrimitiveType.Date or SemanticPrimitiveType.DateTime) &&
                concept.Validations.All(rule => rule.Kind != SemanticValidationRuleKind.Checksum && SemanticValidationRendering.CanRender(rule, context))
            select (property, concept);
    }

    static SemanticValidationRendering.ConceptRendering CommandConceptRendering(SemanticValidationRule rule, SemanticProperty property, SemanticApplicationContext context)
    {
        var types = new SemanticTypeSystem(context);
        var primitive = SemanticValidationRendering.UnderlyingPrimitive(property.Type, context);
        var optionalType = property.Type is { Kind: SemanticTypeReferenceKind.Concept, IsOptional: true, IsCollection: false } &&
            primitive is SemanticPrimitiveType.WholeNumber or SemanticPrimitiveType.DecimalNumber or SemanticPrimitiveType.Boolean or SemanticPrimitiveType.Date or SemanticPrimitiveType.DateTime
                ? types.Type(property.Type)
                : null;
        var enumOperand = property.Type.Kind == SemanticTypeReferenceKind.Concept && !context.Concepts[property.Type.Target].Values.IsEmpty
            ? types.Value(rule.Operand!, property.Type)
            : null;
        return new(optionalType, enumOperand);
    }
}
