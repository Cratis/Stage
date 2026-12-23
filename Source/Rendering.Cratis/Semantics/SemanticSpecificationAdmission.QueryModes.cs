// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Naming;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Checks the query scenario's supported cardinalities and delivery modes.
/// </summary>
internal static partial class SemanticSpecificationAdmission
{
    internal static bool CanEmptyQueryOnly(SemanticSpecification specification, SemanticApplicationContext context) =>
        specification.When is null && specification.WhenAppended is null && specification.WhenCapture is null &&
        specification.WhenTrigger is null && specification.WhenClock is null && specification.WhenRedelivered is null &&
        specification.GivenEvents.IsEmpty && specification.GivenReadModels.IsEmpty && specification.ThenEvents.IsEmpty &&
        specification.ThenReadModels.IsEmpty && specification.ThenQueries is [{ Results.IsEmpty: true } expected] &&
        specification.ThenErrors.Length <= 1 && !specification.ThenDenied &&
        specification.ThenErrors.All(error => error.Code is null && SemanticValidationRendering.CanResolve(error.Message, context)) &&
        context.Queries.TryGetValue(expected.Query, out var query) &&
        (!IsProtected(context, query) || specification.GivenCaller is not null) &&
        !context.Reducers.Any(reducer => reducer.ReadModel == query.ReadModel) &&
        (specification.GivenCaller is null or { Authenticated: true } or { Roles.IsEmpty: true, Claims.IsEmpty: true }) &&
        specification.GivenCaller?.Claims.Any(claim => SemanticCratisAdmission.IsRoleClaim(claim.Type)) != true;

    internal static bool CanRenderLiveCalendarQuery(SemanticSpecification specification, SemanticApplicationContext context)
    {
        if (!HasOnlyQuerySteps(specification) || specification.ThenQueries is not [var expected]) return false;
        if (!context.Queries.TryGetValue(expected.Query, out var query) || !HasObservableProjection(context, query)) return false;
        return HasLiveCalendarGivens(specification, query) && HasObservableSeeds(context, specification, expected, query.ReadModel) &&
            HasLiveQueryExpectation(context, specification, expected);
    }

    /// <summary>
    /// Checks that a clocked view query uses the read-model fold and needs no clock of its own.
    /// </summary>
    /// <param name="specification">The specification.</param>
    /// <param name="context">The indexed semantic application.</param>
    /// <returns>Whether the query can be rendered with timestamped givens.</returns>
    internal static bool CanRenderClockedViewQuery(SemanticSpecification specification, SemanticApplicationContext context) =>
        SemanticSpecificationClock.TryGetViewOccurrence(specification, out _) &&
        specification.ThenQueries is [var expected] &&
        context.Queries.TryGetValue(expected.Query, out var query) &&
        query is { Delivery: SemanticQueryDelivery.Snapshot, Calendar: null } && !IsProtected(context, query) &&
        !SemanticQueryCalendarSupport.UsesClock(query) && CanProjectQueryOnly(specification, context);

    static SemanticKeyedQuery? UnimplementedQuery(SemanticApplicationContext context, SemanticSpecification specification) =>
        specification.ThenQueries.Select(expected => expected.Query).Where(context.UnimplementedQueries.ContainsKey)
            .Select(id => context.Queries[id]).FirstOrDefault();

    static bool HasRenderableQueryExpectations(SemanticApplicationContext context, SemanticSpecification specification) =>
        QueryCalendarRejection(context, specification) is null && AuthorizationRejectionReason(context, specification) is null &&
        QueryArgumentsHaveCompleteValues(context, specification);

    static string? QueryCalendarRejection(SemanticApplicationContext context, SemanticSpecification specification) =>
        CanRenderLiveCalendarQuery(specification, context)
            ? null
            : specification.ThenQueries.Select(expected => UnsupportedCalendar(context.Queries.GetValueOrDefault(expected.Query), specification))
                .FirstOrDefault(reason => reason is not null);

    static string? UnsupportedCalendar(SemanticKeyedQuery? query, SemanticSpecification specification) => query switch
    {
        not { Calendar: not null } => null,
        { Delivery: SemanticQueryDelivery.Live, Where: not null } => SemanticQueryCalendarRendering.Describe(query, "Stage does not render a fixed row filter on a live query."),
        { Delivery: SemanticQueryDelivery.Live } when !specification.GivenReadModels.IsEmpty => SemanticQueryCalendarRendering.Describe(query, "Stage does not generate a seeded live query specification."),
        _ when SemanticQueryCalendarSupport.ContextMember(query) is not null => SemanticQueryCalendarRendering.Describe(query, "Stage does not supply a context calendar member in generated query specifications."),
        _ => null
    };

    static bool HasOnlyQuerySteps(SemanticSpecification specification) => specification is
    {
        When: null, WhenAppended: null, WhenCapture: null, WhenTrigger: null, WhenClock: null, WhenRedelivered: null, GivenCaller: null,
        GivenCaptures.IsDefaultOrEmpty: true, ThenEvents.IsEmpty: true, ThenReadModels.IsEmpty: true, ThenAbsentReadModels.IsEmpty: true,
        ThenErrors.IsEmpty: true, ThenDenied: false, ThenNoEvents: false, ThenReturns: null
    };

    static bool HasObservableProjection(SemanticApplicationContext context, SemanticKeyedQuery query) =>
        query is { Cardinality: SemanticQueryCardinality.Many, Delivery: SemanticQueryDelivery.Live } &&
        (query.Where is not null || SemanticQueryToneRendering.UsesLiteralClockTone(query)) &&
        !IsProtected(context, query) && !context.PerformedQueries.Contains(query.Id) &&
        context.Projections.Values.Any(projection => projection.ReadModel == query.ReadModel);

    static bool HasLiveCalendarGivens(SemanticSpecification specification, SemanticKeyedQuery query)
    {
        if (SemanticQueryCalendarSupport.UsesClock(query) && !SemanticSpecificationClock.TryGetQueryClock(specification, out _)) return false;
        if (SemanticQueryCalendarSupport.ContextMember(query) is not null) return SemanticCommandClockSupport.Iana(specification.GivenTimeZone);
        return specification.GivenTimeZone is null ||
            (SemanticQueryToneRendering.UsesLiteralClockTone(query) && SemanticCommandClockSupport.Iana(specification.GivenTimeZone));
    }

    static bool HasLiveQueryExpectation(SemanticApplicationContext context, SemanticSpecification specification, SemanticSpecificationQueryResult expected) =>
        QueryArgumentsHaveCompleteValues(context, specification) && (expected.Results.IsEmpty || QueryMatches(context, expected, liveCalendar: true));

    static bool HasObservableSeeds(SemanticApplicationContext context, SemanticSpecification specification, SemanticSpecificationQueryResult expected, SemanticId readModel)
    {
        if (!context.ReadModels.TryGetValue(readModel, out var model) ||
            model.Properties.Where(property => property.IsIdentifier).ToArray() is not [var identifier])
        {
            return false;
        }

        return specification.GivenReadModels.IsEmpty
            ? HasObservableEvents(context, specification, expected)
            : HasObservablePins(context, specification, model, identifier);
    }

    static bool HasObservableEvents(SemanticApplicationContext context, SemanticSpecification specification, SemanticSpecificationQueryResult expected) =>
        !specification.GivenEvents.IsEmpty && HasRenderableOrderedGivenEvents(context, specification) &&
        !GivenEventsViolateConstraints(context, specification) && HasExpectedProjectionEvents(context, specification, expected);

    static bool HasObservablePins(SemanticApplicationContext context, SemanticSpecification specification, SemanticReadModel model, SemanticProperty identifier) =>
        specification.GivenEvents.IsEmpty && HasObservablePinKey(context, model, identifier) &&
        specification.GivenReadModels.All(given => given.ReadModel == model.Id && ValuesMatch(given.Values, model.Properties) &&
            IsScalar(given.Key) && given.Values.Any(value => value.TargetProperty == identifier.Id && Equals(value.Value, given.Key)));

    static bool HasObservablePinKey(SemanticApplicationContext context, SemanticReadModel model, SemanticProperty identifier) =>
        HasReadablePinnedKey(context, model.Id) || (!new SemanticTypeSystem(context).IsEventSourceIdentifier(identifier.Type) &&
            context.Projections.Values.Any(projection => projection.ReadModel == model.Id && projection.Scope is not null));

    static bool QueryArgumentsHaveCompleteValues(SemanticApplicationContext context, SemanticSpecification specification) =>
        specification.ThenQueries.All(expected => !context.Queries.TryGetValue(expected.Query, out var query) ||
            ((query.Argument is null || query.Argument.Source is not null || HasCompleteValue(context, query.Argument.Type, expected.Key)) &&
                query.Filters.All(filter => expected.Filters.Where(value => value.Filter == filter.Id)
                    .All(value => HasCompleteValue(context, filter.Type, value.Value)))));

    static bool HasCompleteValue(SemanticApplicationContext context, SemanticTypeReference type, SemanticValue value)
    {
        if (type.IsCollection && value is SemanticArrayValue array)
        {
            return array.Values.All(element => HasCompleteValue(context, type with { IsCollection = false, IsOptional = false }, element));
        }
        if (type.Kind == SemanticTypeReferenceKind.CompositeType && value is SemanticCompositeValue composite)
        {
            return context.Types[type.Target].Properties.All(property =>
                composite.Properties.SingleOrDefault(member => member.TargetProperty == property.Id) is { } member &&
                HasCompleteValue(context, property.Type, member.Value));
        }

        return true;
    }

    static bool CanRenderQueryOnly(SemanticApplicationContext context, SemanticSpecification specification) =>
        specification.ThenAbsentReadModels.IsEmpty &&
        (CanRenderLiveCalendarQuery(specification, context) || CanEmptyQueryOnly(specification, context) || CanDenyQueryOnly(specification, context) ||
            (CanSeedQueryOnly(specification, context) && QueryMatches(context, specification.ThenQueries[0])) ||
            (CanProjectQueryOnly(specification, context) && QueryMatches(context, specification.ThenQueries[0])));

    static bool HasProtectedQueryWithRenderableKey(SemanticSpecificationQueryResult expected, SemanticApplicationContext context) =>
        context.Queries.TryGetValue(expected.Query, out var query) && IsProtected(context, query) &&
        (query.Argument is null || query.Argument.Source is not null || IsScalar(expected.Key));

    static bool TryGetSeedableQuery(SemanticSpecificationQueryResult expected, SemanticApplicationContext context, out SemanticKeyedQuery query) =>
        context.Queries.TryGetValue(expected.Query, out query!) && (query.Argument?.Source is not null || !IsProtected(context, query)) &&
        query is { Cardinality: SemanticQueryCardinality.ZeroOrOne, Delivery: SemanticQueryDelivery.Snapshot };

    static string? AuthorizationRejectionReason(SemanticApplicationContext context, SemanticSpecification specification) =>
        OpaquePolicyRejectionReason(context, specification) ?? ProtectedCollectionRejectionReason(context, specification) ??
        ProtectedLiveLookupRejectionReason(context, specification);

    static string? ProtectedLiveLookupRejectionReason(SemanticApplicationContext context, SemanticSpecification specification) =>
        !specification.ThenDenied && SemanticSpecificationIdentityRendering.HasCommandReplayIdentity(specification) &&
        specification.ThenQueries.Any(expected => !expected.Results.IsEmpty &&
            context.Queries.TryGetValue(expected.Query, out var query) &&
            query is { Cardinality: SemanticQueryCardinality.ZeroOrOne or SemanticQueryCardinality.One, Delivery: SemanticQueryDelivery.Live } &&
            IsProtected(context, query) && !LookupUsesReadableId(context, query))
            ? "A protected live lookup with audit identity replay pins a row that needs the read model's Id as its query key; the Arc scenario cannot observe unkeyed pinned read models."
            : null;

    static bool LookupUsesReadableId(SemanticApplicationContext context, SemanticKeyedQuery query) =>
        context.ReadModels.TryGetValue(query.ReadModel, out var model) && model.Properties.Any(property =>
            property.Id == query.KeyProperty && string.Equals(Identifiers.ToPascalCase(property.Name), "Id", StringComparison.Ordinal));

    static string? ProtectedCollectionRejectionReason(SemanticApplicationContext context, SemanticSpecification specification)
    {
        if (specification.ThenDenied) return null;
        foreach (var expected in specification.ThenQueries.Where(expected => !expected.Results.IsEmpty))
        {
            if (!context.Queries.TryGetValue(expected.Query, out var query) ||
                !IsProtected(context, query) || query.Cardinality != SemanticQueryCardinality.Many)
            {
                continue;
            }
            if (query.Delivery != SemanticQueryDelivery.Live)
            {
                return "A protected snapshot collection success needs a collection-aware query scenario GetInstances store; Arc 22.87 forwards GetInstances to the inner store rather than its seeded events and pinned rows.";
            }
            var routedReplay = specification.GivenEvents.Any(given => given.Route is not null) ||
                SemanticSpecificationRouteRendering.RoutesCommand(specification, context);
            var identityReplay = SemanticSpecificationIdentityRendering.HasCommandReplayIdentity(specification);
            if ((routedReplay || identityReplay) && !HasReadablePinnedKey(context, query.ReadModel))
            {
                return routedReplay
                    ? "A protected live collection with routed replay pins rows that need a readable Key, Subject or Id; Arc 22.87 cannot observe unkeyed pinned read models."
                    : "A protected live collection with audit identity replay pins rows that need a readable Key, Subject or Id; the Arc scenario cannot observe unkeyed pinned read models.";
            }
        }

        return null;
    }

    static bool HasReadablePinnedKey(SemanticApplicationContext context, SemanticId readModel)
    {
        // Flat models emit [Key] only for the first single-result lookup's primitive/value key.
        // Event-source identifiers cannot carry [Key]; Arc also recognizes the generated Id member.
        var lookup = context.DeclaringSlice(readModel).Slice.Queries.FirstOrDefault(query =>
            query.ReadModel == readModel && query.Cardinality == SemanticQueryCardinality.ZeroOrOne);
        var types = new SemanticTypeSystem(context);

        return context.ReadModels[readModel].Properties.Any(property =>
            string.Equals(Identifiers.ToPascalCase(property.Name), "Id", StringComparison.Ordinal) ||
            (lookup?.KeyProperty == property.Id && !types.IsEventSourceIdentifier(property.Type)));
    }
}
