// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Semantics.Projections;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Admits the supported state-view shape.
/// </summary>
internal static partial class SemanticCratisAdmission
{
    internal static IEnumerable<(SemanticProjection Projection, ArtifactRenderDiagnostic Rejection)> DegradableProjections(
        SemanticApplicationContext context,
        SemanticSlice slice)
    {
        if (InvalidStateViewBuilders(context, slice)) yield break;
        foreach (var projection in slice.Projections.Where(projection => projection.Target == SemanticProjectionTargetKind.ReadModel))
        {
            var readModel = context.ReadModels[projection.ReadModel];
            if (context.IsPassive(readModel.Id) || context.PerformedQueryRejections.ContainsKey(readModel.Id) ||
                !GeneratedPascalCase.ProjectionTypeNameIsSafe(projection.Name) ||
                StateViewReadModelRejection(context, slice, readModel, projection) is not null ||
                StateViewReadModelRejection(context, slice, readModel, null) is not null ||
                !ProjectionReferencedEventNamesAreUnique.Check(projection, context.Events))
            {
                continue;
            }

            if (ProjectionRejection(context, projection, readModel) is { } rejection)
            {
                yield return (projection, rejection);
            }
        }
    }

    /// <summary>
    /// Checks whether a query renders with a real body, before query admission records the queries that do not.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <param name="query">The query.</param>
    /// <returns>Whether the generated query answers instead of refusing or throwing.</returns>
    internal static bool IsImplementedQuery(SemanticApplicationContext context, SemanticKeyedQuery query) =>
        QueryShapeRejection(context, query, context.ReadModels.GetValueOrDefault(query.ReadModel)).Rejection is null;

    static void ValidateStateView(
        SemanticApplicationContext context,
        SemanticSlice slice,
        List<ArtifactRenderDiagnostic> diagnostics)
    {
        // A state view that only hosts a graph has no read model: the graph is application-level and rendered with the application.
        if (Graphs.SemanticGraphAdmission.HostsOnlyGraphs(context.Application, slice)) return;

        if (InvalidStateViewBuilders(context, slice))
        {
            diagnostics.Add(Error("STAGE-ESM-007", $"State-view slice '{slice.Name}' needs exactly one projection for each read model.", slice.Id));
            return;
        }

        foreach (var readModel in slice.ReadModels)
        {
            if (context.PerformedQueryRejections.TryGetValue(readModel.Id, out var performedRejection))
            {
                diagnostics.Add(Error("STAGE-ESM-007", performedRejection, readModel.Id));
                continue;
            }

            if (IsBuilderless(context, slice, readModel))
            {
                DegradeBuilderless(context, readModel, diagnostics);
            }

            var projection = slice.Projections.SingleOrDefault(_ => _.ReadModel == readModel.Id);
            if (StateViewReadModelRejection(context, slice, readModel, projection) is { } readModelRejection)
            {
                diagnostics.Add(readModelRejection);
                continue;
            }

            foreach (var query in slice.Queries.Where(query => query.ReadModel == readModel.Id && context.MemberNames.Query(query) != Identifiers.ToPascalCase(query.Name)))
            {
                diagnostics.Add(new(
                    "STAGE-ESM-050",
                    ArtifactRenderDiagnosticSeverity.Information,
                    $"Read model '{readModel.Name}' query '{query.Name}' is emitted as '{context.MemberNames.Query(query)}'; its HTTP route is unchanged.",
                    query.Id));
            }

            if (projection is null)
            {
                continue;
            }

            if (!ProjectionReferencedEventNamesAreUnique.Check(projection, context.Events))
            {
                diagnostics.Add(Error("STAGE-ESM-012", $"Projection '{projection.Name}' references an event with property names that collide in generated C#.", projection.Id));
                continue;
            }

            if (ProjectionRejection(context, projection, readModel) is { } rejection)
            {
                diagnostics.Add(rejection);
            }
        }

        foreach (var query in slice.Queries.Where(query => ValidateQueryAuthorization(context, query, diagnostics) && Policies.SemanticQueryNarrowingRendering.Admits(context, query, diagnostics)))
        {
            var readModel = slice.ReadModels.SingleOrDefault(_ => _.Id == query.ReadModel);
            var (rejection, hasSignature) = QueryShapeRejection(context, query, readModel);
            if (rejection is null)
            {
                continue;
            }

            if (!hasSignature)
            {
                diagnostics.Add(rejection);
                continue;
            }

            context.UnimplementedQueries.Add(query.Id, rejection);
            var warning = new ArtifactRenderDiagnostic(
                ArtifactRenderDegradationCodes.UnsupportedConstruct,
                ArtifactRenderDiagnosticSeverity.Warning,
                $"Query '{query.Name}' is not implemented (501) ({rejection.Code}): {rejection.Message}",
                query.Id);
            diagnostics.Add(warning);
            context.Degradations.Add(new(warning, context.UnimplementedReadModels.ContainsKey(query.ReadModel)
                ? $"Supply a supported projection for '{readModel!.Name}'."
                : $"Use a query shape the Cratis target can render for '{query.Name}'."));
        }
    }

    static bool InvalidStateViewBuilders(SemanticApplicationContext context, SemanticSlice slice) =>
        (slice.ReadModels.Length == 0 && slice.Reducers.IsEmpty) ||
            slice.Projections.Any(projection => !slice.ReadModels.Any(model => model.Id == projection.ReadModel)) ||
            slice.Reducers.Any(reducer => !slice.ReadModels.Any(model => model.Id == reducer.ReadModel)) ||
            slice.ReadModels.Any(model => !context.UnimplementedReadModels.ContainsKey(model.Id) &&
                !context.PerformedQueryRejections.ContainsKey(model.Id) && BuilderCount(slice, model) != ExpectedBuilders(context, slice, model) && !IsBuilderless(context, slice, model));

    static ArtifactRenderDiagnostic? StateViewReadModelRejection(
        SemanticApplicationContext context,
        SemanticSlice slice,
        SemanticReadModel readModel,
        SemanticProjection? projection)
    {
        var composite = SemanticVersionFeatures.HasCompositeKey(readModel);
        if (readModel.Properties.Any(_ => !TypeExists(context, _.Type)) || (!composite && readModel.Properties.Count(_ => _.IsIdentifier) != 1))
        {
            return projection is null
                ? Error("STAGE-ESM-008", $"Read model '{readModel.Name}' needs resolvable properties and one identifier.", readModel.Id)
                : Error("STAGE-ESM-008", $"Projection '{projection.Name}' needs a resolvable read model with one identifier.", projection.Id);
        }

        // Every read model renders as a record with its queries, whether a projection or a reducer
        // builds it, and both are persisted through Chronicle's sinks. So these checks run before
        // the projection-specific ones below.
        if (!ChronicleReadModelPropertyNamesAreSafe.Check(readModel.Properties))
        {
            return projection is null
                ? Error("STAGE-ESM-017", $"Read model '{readModel.Name}' cannot render: a property name collides with Chronicle's property paths or another generated property.", readModel.Id)
                : Error("STAGE-ESM-017", $"Projection '{projection.Name}' cannot render: a read-model property name collides with Chronicle's property paths or another generated property.", projection.Id);
        }

        if (!ReadModelQueryNamesAreUnique(context, slice, readModel))
        {
            return Error("STAGE-ESM-012", $"Read model '{readModel.Name}' cannot render in generated C#: {ReadModelNameCollision(context, slice, readModel)}.", readModel.Id);
        }

        if (composite && SemanticCompositeKeyAdmission.Rejection(context, readModel, projection, slice) is { } compositeRejection)
        {
            return Error(SemanticVersionFeatures.CompositeReadModelKeys, $"Read model '{readModel.Name}' cannot render its composite key: {compositeRejection}", projection?.Id ?? readModel.Id);
        }

        return null;
    }

    static ArtifactRenderDiagnostic? ProjectionRejection(SemanticApplicationContext context, SemanticProjection projection, SemanticReadModel readModel)
    {
        var loweredScope = GeneratedPascalCase.ProjectionNameMatchesReadModel(projection.Name, readModel.Name)
            ? null
            : SemanticFlatProjectionScopes.RenderableScope(projection, readModel, context);
        if ((projection.Scope ?? loweredScope) is { } scope)
        {
            if (!GeneratedPascalCase.ProjectionTypeNameIsSafe(projection.Name))
            {
                return Error("STAGE-ESM-012", $"Projection '{projection.Name}' has a name that collides with its generated C# members.", projection.Id);
            }

            var rejection = SemanticScopedProjectionSupport.Rejection(scope, context, readModel.Properties);
            var reason = rejection ?? (projection.Scope is not null && !projection.Transitions.IsEmpty ? "A scope cannot also have flat transitions." : null);
            return reason is null ? null : Error("STAGE-ESM-017", $"Projection '{projection.Name}' cannot render: {reason}", projection.Id);
        }

        if (projection.Transitions.Length != 1)
        {
            return Error("STAGE-ESM-008", $"Projection '{projection.Name}' does not have one resolvable read-model transition.", projection.Id);
        }

        var transition = projection.Transitions[0];
        if (context.Events.TryGetValue(transition.EventContract, out var sourceEvent) &&
            sourceEvent.Properties.Any(property => !ChronicleEventPropertyNameIsSafe.Check(property.Name)))
        {
            return Error("STAGE-ESM-017", $"Projection '{projection.Name}' cannot render: an event property name collides with Chronicle expression syntax.", projection.Id);
        }

        return FlatProjectionRenders(context, projection, readModel)
            ? null
            : Error("STAGE-ESM-009", $"Projection '{projection.Name}' cannot preserve its affected instance with model-bound Cratis projection semantics.", projection.Id);
    }

    static (ArtifactRenderDiagnostic? Rejection, bool HasSignature) QueryShapeRejection(
        SemanticApplicationContext context,
        SemanticKeyedQuery query,
        SemanticReadModel? readModel)
    {
        if (readModel is null || (query.Argument is { } argument && !TypeExists(context, argument.Type)) ||
            query.Filters.Any(filter => !TypeExists(context, filter.Type)))
        {
            return (Error("STAGE-ESM-010", $"Query '{query.Name}' needs a read model and resolvable parameter types.", query.Id), false);
        }

        if (context.UnimplementedReadModels.TryGetValue(readModel.Id, out var projectionRejection))
        {
            return (projectionRejection, true);
        }

        if (SemanticQueryWhereRendering.Rejection(context, query, readModel) is { } whereRejection)
        {
            return (Error("STAGE-ESM-016", SemanticQueryCalendarRendering.Describe(query, whereRejection), query.Id), true);
        }

        if (SemanticQueryToneRendering.Rejection(context, query, readModel) is { } toneRejection)
        {
            return (Error("STAGE-ESM-016", SemanticQueryCalendarRendering.Describe(query, toneRejection), query.Id), true);
        }

        if (context.PerformedQueries.Contains(query.Id))
        {
            return (null, true);
        }

        return (GeneratedQueryRejection(context, query, readModel), true);
    }

    static ArtifactRenderDiagnostic? GeneratedQueryRejection(SemanticApplicationContext context, SemanticKeyedQuery query, SemanticReadModel readModel)
    {
        if (query.Filters.FirstOrDefault(filter => EsmRangeSurface.UsesMembership(filter.Match, readModel)) is { } membership)
        {
            return Error("STAGE-ESM-016", $"Query '{query.Name}' filter '{membership.Name}' uses collection membership. Chronicle exposes no server-side predicate for collection membership; filtering after GetInstances would fetch all rows.", query.Id);
        }

        if ((query.Argument is { } argument && IsOptionalNotEmptyConcept(context, argument.Type)) || query.Filters.Any(filter => IsOptionalNotEmptyConcept(context, filter.Type)))
        {
            return Error("STAGE-ESM-010", $"Query '{query.Name}' cannot preserve nullable keys or optional concept filters with not-empty rules: Arc skips validation for null arguments while the reference validates supplied null concepts.", query.Id);
        }

        if (IsOptionalLookup(context, query, readModel) && query.Filters.IsDefaultOrEmpty)
        {
            return null;
        }

        if (!IsCollection(context, query, readModel))
        {
            return Error("STAGE-ESM-010", $"Query '{query.Name}' is neither an optional snapshot or live lookup by identifier nor a collection query the renderer can preserve.", query.Id);
        }

        var optionalSeen = false;
        foreach (var filter in query.Filters)
        {
            var preserved = filter.Match is { } match
                ? FilterMatchIsRenderable(context, filter, match, readModel)
                : FilterHasMatchingScalarProperty(context, filter, readModel);
            if (!preserved || !FilterPreservesParameterOrder(filter, optionalSeen))
            {
                return Error("STAGE-ESM-010", $"Query '{query.Name}' cannot preserve {(filter.Match is null ? "equality" : "search")} filter '{filter.Name}' as a scalar parameter in declaration order.", query.Id);
            }

            optionalSeen |= filter.Type.IsOptional;
        }

        return null;
    }

    static int BuilderCount(SemanticSlice slice, SemanticReadModel model) =>
        slice.Projections.Count(_ => _.ReadModel == model.Id) + slice.Reducers.Count(_ => _.ReadModel == model.Id);

    // A read model nothing builds and no performer answers renders as an empty read model: its queries keep their authorization and return nothing.
    static bool IsBuilderless(SemanticApplicationContext context, SemanticSlice slice, SemanticReadModel model) =>
        !context.UnimplementedReadModels.ContainsKey(model.Id) && BuilderCount(slice, model) == 0 && ExpectedBuilders(context, slice, model) == 1;

    static void DegradeBuilderless(SemanticApplicationContext context, SemanticReadModel readModel, List<ArtifactRenderDiagnostic> diagnostics)
    {
        var warning = new ArtifactRenderDiagnostic(
            ArtifactRenderDegradationCodes.UnsupportedConstruct,
            ArtifactRenderDiagnosticSeverity.Warning,
            $"State-view read model '{readModel.Name}' has no projection or reducer; it is rendered as an empty read model.",
            readModel.Id);
        diagnostics.Add(warning);
        context.Degradations.Add(new(warning, $"Add a projection or reducer for '{readModel.Name}' so the generated read model is populated."));
    }

    // A read model is built by exactly one projection or reducer, or - when a performer answers a query for it - by that performer alone.
    static int ExpectedBuilders(SemanticApplicationContext context, SemanticSlice slice, SemanticReadModel model) =>
        slice.Queries.Any(query => query.ReadModel == model.Id && context.PerformedQueries.Contains(query.Id)) &&
        slice.Projections.All(projection => projection.ReadModel != model.Id) && slice.Reducers.All(reducer => reducer.ReadModel != model.Id) ? 0 : 1;

    static bool ReadModelQueryNamesAreUnique(SemanticApplicationContext context, SemanticSlice slice, SemanticReadModel readModel)
    {
        var queries = slice.Queries.Where(query => query.ReadModel == readModel.Id).ToArray();
        var types = new SemanticTypeSystem(context);

        return GeneratedPascalCase.ReadModelMembersAreUnique(readModel.Name, readModel.Properties.Select(property => property.Name), queries.Select(query => query.Name)) &&
            GeneratedPascalCase.QueriesAreUnique(queries.Where(query => query.Argument is null || TypeExists(context, query.Argument.Type))
                .Select(query => (query.Name, QueryParameterTypes(query, types), query.Argument?.Name ?? string.Empty))) &&
            queries.All(query => GeneratedPascalCase.QueryParametersAreUnique(QueryParameterNames(query)));
    }

    static string ReadModelNameCollision(SemanticApplicationContext context, SemanticSlice slice, SemanticReadModel readModel)
    {
        var queries = slice.Queries.Where(query => query.ReadModel == readModel.Id).ToArray();
        var types = new SemanticTypeSystem(context);
        if (!GeneratedPascalCase.RecordTypeNameIsSafe(readModel.Name, readModel.Properties.Length > 0))
        {
            return $"type name '{readModel.Name}' collides with a synthesized record member";
        }
        var property = readModel.Properties.FirstOrDefault(property => !GeneratedPascalCase.RecordMembersAreUnique(readModel.Name, [property.Name]));
        if (property is not null) return $"property '{readModel.Name}.{property.Name}' collides with a generated member";
        var duplicate = queries.Where(query => query.Argument is null || TypeExists(context, query.Argument.Type))
            .GroupBy(query => (Name: Identifiers.ToPascalCase(query.Name), Types: QueryParameterTypes(query, types)))
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null) return $"queries [{string.Join(", ", duplicate.Select(query => $"'{readModel.Name}.{query.Name}({string.Join(", ", QueryParameterNames(query))})'"))}] collide";
        var parameters = queries.FirstOrDefault(query => !GeneratedPascalCase.QueryParametersAreUnique(QueryParameterNames(query)));
        if (parameters is not null) return $"query '{readModel.Name}.{parameters.Name}' parameters [{string.Join(", ", QueryParameterNames(parameters).Select(name => $"'{name}'"))}] collide with each other or the generated 'readModels' parameter";
        var properties = readModel.Properties.GroupBy(property => Identifiers.ToPascalCase(property.Name), StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1).SelectMany(group => group);
        return $"properties [{string.Join(", ", properties.Select(property => $"'{readModel.Name}.{property.Name}'"))}] collide";
    }

    static IEnumerable<string> QueryParameterNames(SemanticKeyedQuery query) =>
        (query.Argument is null ? Enumerable.Empty<string>() : [query.Argument.Name]).Concat(query.Filters.Select(filter => filter.Name));

    static string QueryParameterTypes(SemanticKeyedQuery query, SemanticTypeSystem types) =>
        string.Join(',', (query.Argument is null ? Enumerable.Empty<string>() : [types.Type(query.Argument.Type)])
            .Concat(query.Filters.Select(filter => types.Type(filter.Type))));

    static bool IsOptionalNotEmptyConcept(SemanticApplicationContext context, SemanticTypeReference type) =>
        type is { IsOptional: true, Kind: SemanticTypeReferenceKind.Concept } &&
        context.Concepts[type.Target].Validations.Any(rule => rule.Kind == SemanticValidationRuleKind.NotEmpty);

    static bool IsOptionalLookup(SemanticApplicationContext context, SemanticKeyedQuery query, SemanticReadModel? readModel)
    {
        var identifiers = readModel?.Properties.Where(property => property.IsIdentifier).ToArray() ?? [];

        return query is { Cardinality: SemanticQueryCardinality.ZeroOrOne, Delivery: SemanticQueryDelivery.Snapshot or SemanticQueryDelivery.Live, Argument: { } argument } &&
            identifiers is [var identifier] && query.KeyProperty == identifier.Id && TypeExists(context, argument.Type);
    }

    static bool IsCollection(SemanticApplicationContext context, SemanticKeyedQuery query, SemanticReadModel? readModel) =>
        (readModel, query) is ({ } model, { Cardinality: SemanticQueryCardinality.Many, Delivery: SemanticQueryDelivery.Snapshot or SemanticQueryDelivery.Live }) &&
        (query.Argument is not { } argument || (TypeExists(context, argument.Type) && model.Properties.Any(property => property.Id == query.KeyProperty)));

    static bool FilterHasMatchingScalarProperty(SemanticApplicationContext context, SemanticQueryFilter filter, SemanticReadModel readModel) =>
        readModel.Properties.SingleOrDefault(property => property.Id == filter.Property) is { } property &&
        FilterTypeIsRenderable(context, filter.Type) && property.Type with { IsOptional = false } == filter.Type with { IsOptional = false };

    // A search filter renders as an optional text argument matched by contains/startsWith leaves joined with and/or over text properties of the read model.
    static bool FilterMatchIsRenderable(SemanticApplicationContext context, SemanticQueryFilter filter, SemanticCondition match, SemanticReadModel readModel) =>
        FilterTypeIsRenderable(context, filter.Type) && SemanticValidationRendering.UnderlyingPrimitive(filter.Type, context) == SemanticPrimitiveType.Text &&
        MatchConditionIsRenderable(context, filter, match, readModel);

    static bool MatchConditionIsRenderable(SemanticApplicationContext context, SemanticQueryFilter filter, SemanticCondition condition, SemanticReadModel readModel) => condition switch
    {
        SemanticLogicalCondition logical => MatchConditionIsRenderable(context, filter, logical.Left, readModel) && MatchConditionIsRenderable(context, filter, logical.Right, readModel),
        SemanticComparison { Operator: SemanticComparisonOperator.Contains or SemanticComparisonOperator.StartsWith } comparison =>
            IsPlainPropertyOperand(comparison.Right) && comparison.Right.Property == filter.Id &&
            IsPlainPropertyOperand(comparison.Left) && readModel.Properties.SingleOrDefault(property => property.Id == comparison.Left.Property) is { } property &&
            FilterTypeIsRenderable(context, property.Type) && SemanticValidationRendering.UnderlyingPrimitive(property.Type, context) == SemanticPrimitiveType.Text,
        _ => false
    };

    static bool IsPlainPropertyOperand(SemanticConditionOperand operand) =>
        operand is { Value: null, Read: null, Clock: null, DateOf: false, CallerId: false, CallerUserName: false };

    static bool FilterTypeIsRenderable(SemanticApplicationContext context, SemanticTypeReference type) =>
        TypeExists(context, type) && !IsNested(type) && SemanticValidationRendering.UnderlyingPrimitive(type, context) != SemanticPrimitiveType.DateTime;

    static bool FilterPreservesParameterOrder(SemanticQueryFilter filter, bool optionalSeen) => !optionalSeen || filter.Type.IsOptional;

    static bool IsNested(SemanticTypeReference type) => type.IsCollection || type.Kind == SemanticTypeReferenceKind.CompositeType;
}
