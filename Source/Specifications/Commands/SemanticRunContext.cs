// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.EventSequences;
using Cratis.Chronicle.Identities;
using Cratis.Chronicle.Testing;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Execution;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Specifications.Comparison;
using Cratis.Stage.Specifications.Types;

namespace Cratis.Stage.Specifications.Commands;

/// <summary>
/// Holds the isolated state for a single semantic command scenario.
/// </summary>
/// <param name="commandType">The runtime command type.</param>
/// <param name="command">The command definition.</param>
/// <param name="specification">The specification fixture.</param>
/// <param name="options">The execution options.</param>
/// <param name="runtimeTypes">The runtime event contracts.</param>
/// <param name="eventLog">The fresh Chronicle in-memory event log.</param>
/// <param name="plan">The model's execution plan.</param>
/// <param name="parent">The scenario state shared by an invoked command.</param>
/// <param name="sourcelessCauseSource">The Chronicle source of a sourceless fact that caused this invocation.</param>
internal sealed class SemanticRunContext(Type commandType, SemanticCommand command, SemanticSpecification specification, SemanticSpecificationRunOptions options, SemanticRuntimeTypes runtimeTypes, IEventLog eventLog, SemanticExecutionPlan plan, SemanticRunContext? parent = null, EventSourceId? sourcelessCauseSource = null) : IAsyncDisposable
{
    readonly List<SemanticSpecificationEvent> _facts = parent?._facts ?? [];
    readonly List<ImmutableArray<string>> _factTags = parent?._factTags ?? [];
    readonly List<SemanticValue> _destinations = parent?._destinations ?? [];
    readonly List<EventSourceId> _storageSources = parent?._storageSources ?? [];
    readonly List<DateTimeOffset?> _occurrences = parent?._occurrences ?? [];
    readonly List<Identity?> _auditIdentities = parent?._auditIdentities ?? [];
    readonly Dictionary<SemanticCommandRoute, SemanticFixtureRoute> _routes = [with(comparer: ReferenceEqualityComparer.Instance)];
    readonly SemanticBodyRuleSession? _bodyRules = parent is null && options.BodyExecution is { } execution ? new(plan.Model.Application, execution) : null;
    readonly Lazy<DateTimeOffset> _fallbackOccurrence = new(options.Clock.GetUtcNow);
    readonly Lazy<SemanticCommandClock?> _commandClock = new(() => SemanticCommandClock.For(plan.Model.Application, command, specification));
    string? _sourcelessKey;

    internal SemanticCommandClock? CommandClock => _commandClock.Value;

    internal SemanticRunReads Reads { get; } = new(runtimeTypes);
    internal SemanticBodyExecution? BodyExecution => options.BodyExecution;
    internal SemanticBodyRuleSession? BodyRules => parent?.BodyRules ?? _bodyRules;
    internal CancellationToken CancellationToken { get; init; }
    internal CancellationToken BodyCancellation => parent?.BodyCancellation ?? CancellationToken;
    internal Type CommandType => commandType;
    internal SemanticCommand Command => command;
    internal SemanticSpecification Specification => specification;
    internal SemanticSpecification WorldFixture { get; } = parent?.WorldFixture ?? specification;

    internal Identity? CurrentActionIdentity { get; set; }

    // Whether a reaction invoked this command, rather than the specification's own action.
    internal bool IsInvocation => parent is not null;
    internal SemanticExecutionPlan Plan => plan;
    internal IReadOnlyList<SemanticSpecificationEvent> Facts => _facts;
    internal IReadOnlyList<ImmutableArray<string>> FactTags => _factTags;
    internal IReadOnlyList<SemanticValue> Destinations => _destinations;
    internal IReadOnlyList<EventSourceId> StorageSources => _storageSources;
    internal IReadOnlyList<DateTimeOffset?> Occurrences => _occurrences;
    internal IReadOnlyList<Identity?> AuditIdentities => _auditIdentities;
    internal DateTimeOffset Occurred => AuthoredOccurrence ?? _fallbackOccurrence.Value;
    internal DateTimeOffset? AuthoredOccurrence => OccurrenceOf(specification);
    internal string Tenant => options.Tenant;
    internal SemanticExecutionResponse? Response { get; private set; }
    internal bool HandlerBodyReached { get; set; }

    // Default until an admitted handler body has produced checked facts for this command.
    internal ImmutableArray<(SemanticSpecificationEvent Fact, SemanticValue Destination)> HandlerFacts { get; set; }
    internal SemanticProjectionLoweringRefused? ProjectionLoweringRefusal { get; set; }

    public ValueTask DisposeAsync() => _bodyRules?.DisposeAsync() ?? ValueTask.CompletedTask;

    // An absent authored fixture must stay absent in semantic reactions, regardless of the injectable storage clock.
    internal static DateTimeOffset? OccurrenceOf(SemanticSpecification fixture) =>
        SemanticSpecificationClock.TryGetOccurrence(fixture, out var instant) ||
        SemanticSpecificationClock.TryGetViewOccurrence(fixture, out instant) ? instant : null;

    internal static string Canonical(SemanticValue value) => value switch
    {
        SemanticNullValue => "null",
        SemanticTextValue text => JsonSerializer.Serialize(text.Value),
        SemanticNumberValue number => number.Value.ToString(CultureInfo.InvariantCulture),
        SemanticBooleanValue boolean => boolean.Value ? "true" : "false",
        _ => JsonSerializer.Serialize(value)
    };

    internal static string Canonical(SemanticValue value, SemanticTypeReference type, SemanticApplicationContext context)
    {
        if (SemanticValueShapeAdmission.PayloadRefusal(context, type) is not null) throw new UnsupportedSemanticMapping();
        if (value is SemanticNullValue) return "null";
        if (type.IsCollection && value is SemanticArrayValue array)
        {
            return CanonicalArray(array, type, context);
        }
        if (type.Kind == SemanticTypeReferenceKind.CompositeType && value is SemanticCompositeValue composite)
        {
            return CanonicalComposite(composite, type, context);
        }

        return Canonical(value);
    }

    internal static bool Empty(SemanticValue value) =>
        SemanticValidationRules.Check(new SemanticValidationRule(default, SemanticValidationRuleKind.NotEmpty, null, null), value).Status == SemanticRuleStatus.Failed;

    internal static SemanticValue Evaluate(SemanticExpression expression, Dictionary<SemanticId, SemanticValue> inputs, IReadOnlyDictionary<string, IReadOnlyDictionary<SemanticId, SemanticValue>>? reads = null) => expression switch
    {
        SemanticValueExpression literal => literal.Value,
        SemanticReadPathExpression read => reads![read.Read].GetValueOrDefault(read.PropertyId, SemanticValue.Null),
        SemanticResolvedExpression { Root: SemanticExpressionRootKind.Command, Source: SemanticExpressionSourceKind.Property } reference => inputs[reference.Target],
        _ => throw new UnsupportedSemanticMapping()
    };

    internal void CompleteResponse()
    {
        var inputs = Inputs();
        Response = command.Response switch
        {
            SemanticScalarCommandResponse scalar => new SemanticScalarExecutionResponse(inputs[scalar.Source]),
            SemanticRecordCommandResponse record => new SemanticRecordExecutionResponse([.. record.Fields.Select(field => new SemanticExecutionResponseField(field.Name, inputs[field.Source]))]),
            _ => null
        };
    }

    // The instances a policy that reads recorded state decides from: the read models the specification gave and the ones the facts so far project.
    internal IEnumerable<SemanticReadModelInstance> ReadModelInstances(SemanticId readModel)
    {
        var defaults = new Defaults(new SemanticClientArtifactsProvider([.. plan.Events.Keys.Select(runtimeTypes.For)]));
        return SemanticRunProjections.ForReadModel(plan, readModel, this, runtimeTypes, defaults).Select(projected => new SemanticReadModelInstance(projected.ReadModel, projected.Key, projected.Values));
    }

    // Only appending given history can resolve the action's storage source.
    internal Task Append(SemanticSpecificationEvent fact, CancellationToken cancellationToken) =>
        Append(fact, fact.EventSource?.Value ?? SemanticValue.Null, (AuthoredOccurrence, [], Given: true), cancellationToken);

    internal Task Append(SemanticSpecificationEvent fact, SemanticValue destination, CancellationToken cancellationToken) =>
        Append(fact, destination, AuthoredOccurrence, cancellationToken);

    internal Task Append(SemanticSpecificationEvent fact, SemanticValue destination, DateTimeOffset? occurred, CancellationToken cancellationToken) =>
        Append(fact, destination, (occurred, []), cancellationToken);

    internal Task Append(SemanticSpecificationEvent fact, SemanticValue destination, (DateTimeOffset? Occurred, ImmutableArray<string> Tags) metadata, CancellationToken cancellationToken) =>
        Append(fact, destination, (metadata.Occurred, metadata.Tags, Given: false), cancellationToken);

    internal SemanticPreparedFact Prepare(SemanticSpecificationEvent fact, SemanticValue destination, DateTimeOffset? occurred, ImmutableArray<string> productionTags = default) =>
        Prepare(fact, destination, (occurred, productionTags, Given: false));

    internal async Task Append(SemanticPreparedFact prepared, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fact = prepared.Fact;
        var result = await eventLog.Append(
            prepared.Source,
            prepared.Instance,
            eventStreamType: prepared.StreamType,
            eventStreamId: prepared.StreamId,
            eventSourceType: prepared.SourceType,
            occurred: prepared.Occurred ?? Occurred);
        if (!result.IsSuccess)
        {
            throw new SemanticAppendFailed($"The in-memory append for '{fact.EventContract}' failed: {string.Join(", ", result.Errors)}");
        }

        // Track the exact semantic sequence alongside the fact, independently of Chronicle storage.
        _facts.Add(fact);
        _factTags.Add(prepared.Tags);
        _destinations.Add(prepared.Destination);
        _storageSources.Add(prepared.Source);
        _occurrences.Add(prepared.Occurred);
        _auditIdentities.Add(CurrentActionIdentity);
    }

    // Screenplay 4.206.0 SemanticCommandExecution.ResolveRoutes: every production override and the command route resolve
    // eagerly, in that order, before the first append, and a production without an override keeps the command route.
    internal bool TryResolveRoute(out StreamIdFormatFailure failure)
    {
        var inputs = specification.When!.Values.ToDictionary(value => value.TargetProperty, value => value.Value);
        _routes.Clear();
        failure = StreamIdFormatFailure.None;
        foreach (var route in command.Produces.Select(produced => produced.Route).Append(command.Route).OfType<SemanticCommandRoute>())
        {
            var fixture = new SemanticFixtureRoute(route.Source, route.Stream)
            {
                StreamId = route.StreamId is null ? null : Evaluate(route.StreamId, inputs),
                StreamIdParts = [.. route.StreamIdParts.Select(part => new SemanticFixtureRoutePart(part.Part, Evaluate(part.Value, inputs)))]
            };
            if (!SemanticRunRoutes.TryFormat(plan.Model.Application, fixture, out _, out failure)) return false;
            _routes[route] = fixture;
        }

        return true;
    }

    internal bool Holds(SemanticProducedEvent produced) => produced.When is null || SemanticRuleEvaluation.Condition(produced.When, Inputs(), Reads.Values, SemanticDateComparisons.Participants(Plan.Model.Application, Command), CommandClock);

    internal SemanticCommandBodyResult InvokeHandler()
    {
        var values = new SemanticCompositeValue([.. Inputs().Select(input => new SemanticPropertyValue(input.Key, input.Value))]);
        return BodyRules!.Handle(command, new(values, null, null, null, null, null), BodyCancellation);
    }

    internal (SemanticSpecificationEvent Fact, SemanticValue Destination) Produce(SemanticProducedEvent produced)
    {
        var inputs = Inputs();
        return ProduceWith(produced, [.. produced.Mappings.Select(mapping => new SemanticPropertyValue(mapping.TargetProperty, MappingValue(mapping.Source, inputs)))]);
    }

    // Destination, identity and route are the same whether mappings or a handler body supplied the values.
    internal (SemanticSpecificationEvent Fact, SemanticValue Destination) ProduceWith(SemanticProducedEvent produced, ImmutableArray<SemanticPropertyValue> values)
    {
        var inputs = Inputs();
        var expression = produced.Destination ?? command.Destination?.Value;
        var destination = expression is null ? specification.When!.EventSource!.Value : Evaluate(expression, inputs, Reads.Values);
        var identityType = expression is SemanticResolvedExpression resolved
            ? command.Properties.Single(property => property.Id == resolved.Target).Type
            : command.Destination?.Type ?? specification.When!.EventSource?.Type;
        var identity = identityType is not null ? new SemanticEventSourceIdentity(identityType, destination) : null;
        return (new(produced.EventContract, values) { EventSource = identity, Route = (produced.Route ?? command.Route) is { } route ? _routes[route] : null }, destination);
    }

    internal bool ClockMappingOverflows(IEnumerable<SemanticProducedEvent> productions)
    {
        if (AuthoredOccurrence is not { } instant || !SemanticCommandClockSupport.UsesMapping(Command)) return false;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(SemanticCommandClock.Zone(Plan.Model.Application, Command, specification));
        return productions.SelectMany(produced => produced.Mappings).Select(mapping => mapping.Source).OfType<SemanticClockExpression>()
            .Any(clock => !SemanticCommandClockSupport.OffsetFits(clock.Operand, instant.ToUniversalTime(), zone));
    }

    static string CanonicalArray(SemanticArrayValue array, SemanticTypeReference type, SemanticApplicationContext context) =>
        $"[{string.Join(',', array.Values.Select(element => Canonical(element, type with { IsCollection = false, IsOptional = false }, context)))}]";

    static string CanonicalComposite(SemanticCompositeValue composite, SemanticTypeReference type, SemanticApplicationContext context)
    {
        var properties = context.Types[type.Target].Properties.ToDictionary(property => property.Id);

        return $"{{{string.Join(',', composite.Properties.Select(member => $"{JsonSerializer.Serialize(properties[member.TargetProperty].Name)}:{Canonical(member.Value, properties[member.TargetProperty].Type, context)}"))}}}";
    }

    static string ExplicitStorageKey(SemanticValue destination) => destination switch
    {
        SemanticTextValue text => text.Value,
        SemanticNumberValue number => number.Value.ToString(CultureInfo.InvariantCulture),
        SemanticBooleanValue boolean => boolean.Value.ToString(CultureInfo.InvariantCulture),
        _ => throw new UnsupportedSemanticMapping()
    };

    async Task Append(SemanticSpecificationEvent fact, SemanticValue destination, (DateTimeOffset? Occurred, ImmutableArray<string> Tags, bool Given) metadata, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await Append(Prepare(fact, destination, metadata), cancellationToken);
        }
        catch (SemanticProjectionLoweringRefused exception)
        {
            ProjectionLoweringRefusal = exception;
            throw;
        }
    }

    SemanticPreparedFact Prepare(SemanticSpecificationEvent fact, SemanticValue destination, (DateTimeOffset? Occurred, ImmutableArray<string> Tags, bool Given) metadata)
    {
        var instance = runtimeTypes.Materialize(fact);
        var source = StorageSource(destination, metadata.Given);
        var route = SemanticRunRoutes.Format(plan, fact.Route);
        var tags = plan.Events[fact.EventContract].Tags;
        if (tags.IsDefault) tags = [];
        if (!metadata.Tags.IsDefaultOrEmpty) tags = tags.AddRange(metadata.Tags);

        return new(
            fact,
            destination,
            instance,
            source,
            route is null ? EventStreamType.All : new EventStreamType(route.StreamKind),
            route?.StreamId is null ? EventStreamId.Default : new EventStreamId(route.StreamId),
            route is null ? EventSourceType.Default : new EventSourceType(route.SourceKind),
            metadata.Occurred,
            tags);
    }

    // Chronicle's storage source never becomes the fact's modeled destination or typed context.
    EventSourceId StorageSource(SemanticValue destination, bool given) => (destination, given) switch
    {
        (SemanticNullValue, true) => new(_sourcelessKey ??= ActionStorageKey()),
        (SemanticNullValue, false) => sourcelessCauseSource ?? new("stage:semantic-null"),
        _ => new(ExplicitStorageKey(destination))
    };

    // This selection only places fixtures. Authorization and command preflight own any rejection.
    ImmutableArray<SemanticProducedEvent> TakenForPlacement() =>
        SemanticProductionPlacement.Taken(Plan.Model.Application, command, specification, () => command.Produces.Where(Holds));

    string ActionStorageKey()
    {
        var (source, ambiguous) = SemanticSourcelessGivens.ActionSource(specification, command, () => TakenForPlacement());

        // The action's stream cannot be chosen before the facts its conditions read exist.
        if (ambiguous) throw new UnsupportedSemanticMapping();

        return source?.Value is { } value and not SemanticNullValue
            ? ExplicitStorageKey(value)
            : SemanticSourcelessGivens.NoActionSource(specification);
    }

    SemanticValue MappingValue(SemanticExpression source, Dictionary<SemanticId, SemanticValue> inputs) => source switch
    {
        SemanticClockExpression clock => CommandClock!.Value(clock.Operand),
        SemanticEventContextExpression { Value: SemanticEventContextValueKind.Occurred } => SemanticValue.Text(Occurred.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)),
        _ => Evaluate(source, inputs, Reads.Values)
    };

    Dictionary<SemanticId, SemanticValue> Inputs() => specification.When!.Values.Concat(specification.When.GeneratedValues).ToDictionary(value => value.TargetProperty, value => value.Value);
}
