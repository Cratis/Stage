// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Rendering.Cratis.Scaffolding;
using Cratis.Stage.Rendering.Cratis.Semantics.Projections;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Renders the admitted state-view ESM capability as a Cratis model-bound read model.
/// </summary>
internal static class SemanticStateViewArtifactRenderer
{
    /// <summary>
    /// Renders one state-view slice.
    /// </summary>
    /// <param name="located">The located semantic slice.</param>
    /// <param name="context">The indexed semantic application.</param>
    /// <returns>The generated slice source.</returns>
    public static RenderedFile Render(LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        var builder = context.CodeBuilder().Namespace(SliceNaming.Namespace(context.RootNamespace, located.Path));
        ConfigureWrittenSlice(builder, located, context);
        RenderMembers(builder, located, context);
        RenderDeclaredEvents(builder, located, context);
        var path = Path.Combine([.. SliceNaming.FolderPath(located.Path), SliceNaming.FileName(located.Slice.Name)]);
        return new(path, builder.ToString())
        {
            Sources = [located.Slice.Id, .. located.Slice.ReadModels.Select(_ => _.Id),
                .. located.Slice.Projections.Select(_ => _.Id), .. located.Slice.Queries.Select(_ => _.Id),
                .. located.Slice.Events.Select(_ => _.Id), .. SelfReducerSources(located, context)]
        };
    }

    internal static void Configure(CSharpCodeBuilder builder, LocatedSemanticSlice located, SemanticApplicationContext context) =>
        context.ReducerBindings(located).Configure(builder);

    internal static void ConfigureWrittenSlice(CSharpCodeBuilder builder, LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        var keepCommon = context.ImportedSharedTypes.Count == 0 ||
            SemanticStateChangeArtifactRenderer.NeedsCommon(located, context, useOriginTypes: true) ||
            located.Slice.ReadModels.SelectMany(model => model.Properties).Any(property => SemanticTypeSystem.DeclarationNeedsCommon(property.Type)) ||
            located.Slice.Queries.Any(QueryNeedsCommon);
        if (keepCommon)
        {
            Configure(builder, located, context);
            return;
        }
        foreach (var import in context.ReducerBindings(located).Imports.Where(import => import != context.CommonNamespace)) builder.Using(import);
    }

    internal static void ConfigureImports(CSharpCodeBuilder builder, LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        var ownNamespace = SliceNaming.Namespace(context.RootNamespace, located.Path);
        builder.Using("Cratis.Arc.Authorization")
            .Using("Cratis.Arc.Queries.ModelBound")
            .Using("Cratis.Chronicle.Events")
            .Using("Cratis.Chronicle.Projections.ModelBound")
            .Using("Cratis.Chronicle.ReadModels");
        ConfigurePerformerImports(builder, located, context);
        if (context.SelfReducers(located).Any())
        {
            builder.Using($"{context.RootNamespace}.TypedContexts");
        }
        if (located.Slice.ReadModels.SelectMany(_ => _.Properties).Any(_ => SemanticTypeSystem.DeclarationNeedsCommon(_.Type)) ||
            located.Slice.Queries.Any(QueryNeedsCommon))
        {
            builder.Using(context.CommonNamespace);
        }

        foreach (var projection in located.Slice.Projections)
        {
            foreach (var eventId in ProjectionReferencedEventNamesAreUnique.Contracts(projection))
            {
                var eventNamespace = SliceNaming.Namespace(context.RootNamespace, context.DeclaringSlice(eventId).Path);
                if (!string.Equals(ownNamespace, eventNamespace, StringComparison.Ordinal))
                {
                    builder.Using(eventNamespace);
                }
            }
        }

        if (located.Slice.Queries.Length > 0 || located.Slice.Projections.Any(_ => _.Scope is not null))
        {
            builder.Using("Cratis.Chronicle.Keys");
        }
    }

    // An event a state-view slice declares (the projection removes or reads it, another slice's command may produce it) is generated
    // with the slice: nothing else renders it. An automation slice renders its own events.
    internal static void RenderDeclaredEvents(CSharpCodeBuilder builder, LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        var types = new SemanticTypeSystem(context) { UseOriginTypes = true };
        foreach (var declaredEvent in located.Slice.Events.Where(context.RendersEventLocally))
        {
            builder.BlankLine();
            SemanticStateChangeArtifactRenderer.RenderEvent(builder, declaredEvent, types, context);
        }
    }

    internal static void RenderMembers(CSharpCodeBuilder builder, LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        var types = new SemanticTypeSystem(context);
        var firstModel = true;
        foreach (var readModel in located.Slice.ReadModels)
        {
            if (!firstModel)
            {
                builder.BlankLine();
            }

            firstModel = false;
            var projection = context.Projections.Values.SingleOrDefault(_ => _.ReadModel == readModel.Id);
            var queries = located.Slice.Queries.Where(_ => _.ReadModel == readModel.Id).ToArray();
            var modelBound = projection is not null && SemanticModelBoundProjectionRenderer.Expresses(projection, readModel, context);
            if (context.OmittedEventContextMappings.TryGetValue(readModel.Id, out var omitted) && context.OmittedOptionalMappings.TryGetValue(readModel.Id, out var omittedOptional))
            {
                foreach (var path in omitted)
                {
                    builder.Line($"// STAGE-DEGRADE-002: $eventContext.{path} mapping omitted (Stage#876)");
                }

                foreach (var path in omittedOptional)
                {
                    builder.Line($"// STAGE-DEGRADE-002: {path} mapping omitted (reached through an optional property)");
                }
            }
            else if (context.UnimplementedReadModels.ContainsKey(readModel.Id))
            {
                builder.Line("// STAGE-DEGRADE-002: the unsupported projection is not registered");
            }
            else if (context.Degradations.Exists(degradation => degradation.Diagnostic.Artifact == readModel.Id))
            {
                builder.Line("// STAGE-DEGRADE-002: no projection or reducer builds this read model");
            }

            context.Docs(readModel.Id).Render(builder, $"Represents {Identifiers.ToWords(readModel.Name)}.")
                .Parameters(OrderedProperties(readModel.Properties));
            if (SemanticVersionFeatures.HasCompositeKey(readModel))
            {
                builder.Parameter(SemanticCompositeKeyAdmission.KeyPropertyName, "The composite read-model key.");
            }
            RenderProjectionAttributes(builder, readModel, context);
            RenderReducerAttributes(builder, readModel, located, context);
            var reducer = located.Slice.Reducers.SingleOrDefault(candidate => candidate.ReadModel == readModel.Id);
            var self = reducer is not null && context.SelfReduces(reducer.ReadModel);
            RenderPassivity(builder, readModel, context);
            builder.Attribute("global::Cratis.Arc.Queries.ModelBound.ReadModelAttribute")
                .OpenBlock(Declaration(readModel, located, context));
            var implemented = queries.Where(query => !context.UnimplementedQueries.ContainsKey(query.Id)).ToArray();
            foreach (var (name, summary) in SemanticQueryToneRendering.Members(implemented))
            {
                builder.Summary(summary).Line($"public string? {name} {{ get; init; }}").BlankLine();
            }

            foreach (var query in queries)
            {
                RenderQuery(builder, query, readModel, types, context);
            }

            foreach (var query in implemented.Where(query => query.Where is not null))
            {
                SemanticQueryWhereRendering.RenderMatch(builder, query, readModel, context.MemberNames.Query(query), context);
            }

            foreach (var query in implemented.Where(query => query.Tones is not null))
            {
                SemanticQueryToneRendering.RenderApply(builder, query, readModel, context.MemberNames.Query(query), context);
            }

            if (self)
            {
                builder.BlankLine();
                SemanticReducerArtifactRenderer.RenderTransitions(builder, reducer!, context);
            }
            builder.EndBlock();
            if (SemanticVersionFeatures.HasCompositeKey(readModel))
            {
                builder.BlankLine().Fragment(CompositeKeyRecord(readModel, types));
            }

            if (!modelBound && projection?.Scope is { } scope)
            {
                builder.BlankLine().Fragment(SemanticScopedProjectionRenderer.Render(projection, readModel, scope, context));
            }
        }
    }

    internal static IOrderedEnumerable<SemanticProperty> OrderedProperties(IEnumerable<SemanticProperty> properties) =>
        properties.OrderBy(property => property.Id.ToString(), StringComparer.Ordinal);

    internal static bool QueryNeedsCommon(SemanticKeyedQuery query) =>
        (query.Argument is not null && SemanticTypeSystem.DeclarationNeedsCommon(query.Argument.Type)) ||
        query.Filters.Any(filter => SemanticTypeSystem.DeclarationNeedsCommon(filter.Type));

    internal static IEnumerable<SemanticId> SelfReducerSources(LocatedSemanticSlice located, SemanticApplicationContext context) =>
        context.SelfReducers(located).SelectMany(reducer => reducer.Transitions.Select(transition => transition.EventContract)).Distinct();

    internal static string ModelDeclaration(SemanticReadModel model, SemanticTypeSystem types, IReadOnlyList<SemanticKeyedQuery> queries, bool reducerInput) =>
        ModelDeclaration(model, types, queries, new ReadModelParameterRendering(reducerInput));

    internal static string ModelDeclaration(SemanticReadModel model, SemanticTypeSystem types, IReadOnlyList<SemanticKeyedQuery> queries, ReadModelParameterRendering rendering) =>
        $"public record {Identifiers.ToPascalCase(model.Name)}({ScopedParameters(model, types, queries, rendering)})";

    // Chronicle identifies an instance with one object-valued key, so a composite-keyed model carries the key record
    // as its [Key] property next to the declared properties, which keep their own values.
    internal static string CompositeKeyRecord(SemanticReadModel readModel, SemanticTypeSystem types) =>
        $"/// <summary>\n/// Identifies one {Identifiers.ToPascalCase(readModel.Name)} by its key parts.\n/// </summary>\n" +
        string.Join('\n', OrderedProperties(readModel.Properties.Where(property => property.IsIdentifier)).Select(property =>
            $"/// <param name=\"{Identifiers.ToPascalCase(property.Name)}\">The {Identifiers.ToPascalCase(property.Name)} key part.</param>")) +
        $"\npublic record {SemanticCompositeKeyAdmission.KeyTypeName(readModel)}({string.Join(", ", OrderedProperties(readModel.Properties.Where(property => property.IsIdentifier)).Select(property => $"{types.Type(property.Type)} {Identifiers.ToPascalCase(property.Name)}"))});";

    internal static string ScopedParameters(SemanticReadModel readModel, SemanticTypeSystem types, IReadOnlyList<SemanticKeyedQuery> queries, bool reducerInput) =>
        ScopedParameters(readModel, types, queries, new ReadModelParameterRendering(reducerInput));

    internal static string ScopedParameters(SemanticReadModel readModel, SemanticTypeSystem types, IReadOnlyList<SemanticKeyedQuery> queries, ReadModelParameterRendering rendering) =>
        SemanticVersionFeatures.HasCompositeKey(readModel)
            ? string.Join(", ", OrderedProperties(readModel.Properties).Select(property => $"{types.Type(property.Type)} {Identifiers.ToPascalCase(property.Name)}")
                .Prepend($"[global::Cratis.Chronicle.Keys.KeyAttribute] {SemanticCompositeKeyAdmission.KeyTypeName(readModel)} {SemanticCompositeKeyAdmission.KeyPropertyName}"))
            : string.Join(", ", OrderedProperties(readModel.Properties).Select(property =>
            $"{((property.IsIdentifier || queries.Any(_ => _.Cardinality == SemanticQueryCardinality.ZeroOrOne && _.KeyProperty == property.Id)) && !types.IsEventSourceIdentifier(property.Type) ? "[global::Cratis.Chronicle.Keys.KeyAttribute] " : string.Empty)}{rendering.Attributes?.Invoke(property)}{types.Type(property.Type, rendering.ReducerInput)} {Identifiers.ToPascalCase(property.Name)}"));

    internal static string Parameters(
        SemanticReadModel readModel,
        SemanticProjectionTransition transition,
        SemanticEventContract @event,
        SemanticTypeSystem types,
        SemanticKeyedQuery? keyedQuery) =>
        string.Join(", ", OrderedProperties(readModel.Properties).Select(property =>
        {
            var mapping = transition.Mappings.Single(_ => _.TargetProperty == property.Id);
            var source = (SemanticResolvedExpression)mapping.Source;
            var eventProperty = @event.Properties.Single(_ => _.Id == source.Target);
            var targetName = Identifiers.ToPascalCase(property.Name);
            var sourceName = Identifiers.ToPascalCase(eventProperty.Name);
            var attribute = string.Equals(targetName, sourceName, StringComparison.Ordinal)
                ? string.Empty
                : $"[global::Cratis.Chronicle.Projections.ModelBound.SetFromAttribute<{types.EventType(@event)}>(nameof({types.EventType(@event)}.{sourceName}))] ";
            var key = keyedQuery?.KeyProperty == property.Id && !types.IsEventSourceIdentifier(property.Type) ? "[global::Cratis.Chronicle.Keys.KeyAttribute] " : string.Empty;
            return $"{key}{attribute}{types.Type(property.Type)} {targetName}";
        }));

    internal static void RenderQuery(
        CSharpCodeBuilder builder,
        SemanticKeyedQuery query,
        SemanticReadModel readModel,
        SemanticTypeSystem types,
        SemanticApplicationContext context)
    {
        var readModelName = Identifiers.ToPascalCase(readModel.Name);
        var methodName = context.MemberNames.Query(query);
        var documentation = RenderQueryDocumentation(builder, query, context);
        if (context.UnimplementedQueries.ContainsKey(query.Id))
        {
            SemanticQueryContextRuntime.RenderPlaceholder(documentation, query, readModelName, methodName, types);
            return;
        }

        if (context.PerformedQueries.Contains(query.Id))
        {
            RenderPerformedQuery(documentation, query, readModelName, methodName, types, context);
            return;
        }

        if (query is { Cardinality: SemanticQueryCardinality.ZeroOrOne, Delivery: SemanticQueryDelivery.Live })
        {
            RenderObservableLookup(
                documentation,
                readModelName,
                $"public static global::System.Reactive.Subjects.ISubject<{readModelName}?> {methodName}(global::Cratis.Chronicle.ReadModels.IReadModels readModels, {KeyParameter(query.Argument!, types)})",
                KeyPredicates(query, readModel, types).Single(),
                query,
                types,
                context);
            return;
        }

        if (query is { Cardinality: SemanticQueryCardinality.Many, Delivery: SemanticQueryDelivery.Live } || !query.Filters.IsDefaultOrEmpty || query.Tones is not null || query.Where is not null)
        {
            RenderCollectionQuery(documentation, query, readModel, types, context);
            return;
        }

        if (query.Argument is null)
        {
            documentation.ExpressionMember(
                $"public static async global::System.Threading.Tasks.Task<global::System.Collections.Generic.IEnumerable<{readModelName}>> {methodName}(global::Cratis.Chronicle.ReadModels.IReadModels readModels)",
                $"await readModels.GetInstances<{readModelName}>()");
            return;
        }

        var argument = QueryArgument.For(query.Argument, types);
        if (query.Cardinality == SemanticQueryCardinality.Many)
        {
            var property = readModel.Properties.Single(_ => _.Id == query.KeyProperty);
            new SemanticCallerQueryRendering(query, types, context).Member(
                documentation,
                $"public static async global::System.Threading.Tasks.Task<global::System.Collections.Generic.IEnumerable<{readModelName}>> {methodName}(global::Cratis.Chronicle.ReadModels.IReadModels readModels, {KeyParameter(query.Argument, types)})",
                $"global::System.Linq.Enumerable.Where(await readModels.GetInstances<{readModelName}>(), instance => global::System.Collections.Generic.EqualityComparer<{types.Type(query.Argument.Type)}>.Default.Equals(instance.{Identifiers.ToPascalCase(property.Name)}, {argument.Name}))");
            return;
        }

        // Arc's analyzers flag a raw string or Guid parameter that the method converts to an event source id, so declare the id itself.
        var raw = query.Argument.Type.Kind == SemanticTypeReferenceKind.Primitive && query.Argument.Type.Primitive is SemanticPrimitiveType.Text or SemanticPrimitiveType.Uuid;
        var parameter = raw && query.Argument.Source is null ? $"global::Cratis.Chronicle.Events.EventSourceId {argument.Name}" : KeyParameter(query.Argument, types);
        new SemanticCallerQueryRendering(query, types, context).Member(
            documentation,
            $"public static async global::System.Threading.Tasks.Task<{readModelName}?> {methodName}(global::Cratis.Chronicle.ReadModels.IReadModels readModels, {parameter})",
            $"await readModels.GetInstanceById<{readModelName}>({(raw && query.Argument.Source is null ? argument.Name : $"(global::Cratis.Chronicle.Events.EventSourceId){argument.Name}")})");
    }

    static CSharpCodeBuilder RenderQueryDocumentation(CSharpCodeBuilder builder, SemanticKeyedQuery query, SemanticApplicationContext context)
    {
        var documentation = context.Docs(query.Id).Render(builder.BlankLine(), $"Queries {Identifiers.ToWords(context.ReadModels[query.ReadModel].Name)} through {context.MemberNames.Query(query)}.");
        var placeholder = context.UnimplementedQueries.ContainsKey(query.Id);
        if (placeholder || !context.PerformedQueries.Contains(query.Id))
        {
            if (!placeholder)
            {
                documentation.Parameter("readModels", "The read-model store.");
            }

            if (query.Argument is { Source: null } argument)
            {
                documentation.Parameter(QueryArgument.For(argument, new SemanticTypeSystem(context)).Name, $"The {Identifiers.ToWords(argument.Name)} to query.");
            }
            foreach (var filter in query.Filters)
            {
                documentation.Parameter(
                    Identifiers.EscapeKeyword(Identifiers.ToCamelCase(filter.Name)),
                    filter.Match is null
                        ? $"The {Identifiers.ToWords(filter.Name)} filter."
                        : $"The text to search for; empty or omitted matches every {Identifiers.ToWords(context.ReadModels[query.ReadModel].Name)}.");
            }
        }
        documentation.Returns("The matching read-model result.");
        if (query.Argument?.Source is not null)
        {
            documentation.Attribute($"global::{context.RootNamespace}.GeneratedPolicies.CallerSourcedQueryAttribute");
        }

        documentation.Attribute(SemanticAuthorizationAttributes.For(query, context));
        if (context.MemberNames.Query(query) != Identifiers.ToPascalCase(query.Name))
        {
            var path = GeneratedApiRoutes.QueryPath(SliceNaming.Namespace(context.RootNamespace, context.DeclaringSlice(query.Id).Path), Identifiers.ToPascalCase(query.Name));
            documentation.Attribute($"global::Cratis.Arc.Queries.ModelBound.PathAttribute({CSharpCodeBuilder.StringLiteral(path)})");
        }
        return documentation;
    }

    static void RenderPassivity(CSharpCodeBuilder builder, SemanticReadModel readModel, SemanticApplicationContext context)
    {
        if (context.IsPassive(readModel.Id))
        {
            builder.Attribute("global::Cratis.Chronicle.ReadModels.Passive");
        }

        // Screenplay refuses a sink on a passive read model (PLAY0935), as Chronicle's CHR0069 refuses [Sink] with [Passive].
        if (context.Sinks.ExternalFor(readModel.Id) is { } external)
        {
            // The external service is the storage, so this replaces [Sink]: Chronicle refuses both on one read model (CHR0085).
            var remove = external.Remove is null ? string.Empty : $", Remove = {CSharpCodeBuilder.StringLiteral(external.Remove)}";

            // Replay is a policy that can only narrow what the operations allow, so it is rendered only when the model states it; otherwise the client derives it from the operations.
            var replay = external.StatedReplay is { } stated ? $", Replay = global::Cratis.Chronicle.Sinks.ExternalServiceReplay.{(stated == SemanticSinkReplay.None ? "None" : "Allowed")}" : string.Empty;
            builder.Attribute($"global::Cratis.Chronicle.Sinks.ExternalServiceSink({CSharpCodeBuilder.StringLiteral(external.Service)}, {CSharpCodeBuilder.StringLiteral(external.Upsert)}{remove}, Read = {CSharpCodeBuilder.StringLiteral(external.Read)}{replay})");
        }
        else if (context.SinkOf(readModel.Id) is { } sink)
        {
            builder.Attribute($"global::Cratis.Chronicle.Sinks.Sink({CSharpCodeBuilder.StringLiteral(sink)})");
        }
    }

    // A performer owns the result; retain the route and shape whether its body is available or not.
    static void RenderProjectionAttributes(CSharpCodeBuilder builder, SemanticReadModel readModel, SemanticApplicationContext context)
    {
        var projection = context.Projections.Values.SingleOrDefault(candidate => candidate.ReadModel == readModel.Id);
        if (projection is null) return;
        if (SemanticModelBoundProjectionRenderer.Expresses(projection, readModel, context))
        {
            foreach (var attribute in SemanticModelBoundProjectionRenderer.ClassAttributes(projection, context))
            {
                builder.Attribute(attribute);
            }
        }
        if (projection.Scope is null)
        {
            var @event = context.Events[projection.Transitions.Single().EventContract];
            builder.Attribute($"global::Cratis.Chronicle.Projections.ModelBound.FromEventAttribute<{new SemanticTypeSystem(context).EventType(@event)}>");
        }
    }

    static void RenderReducerAttributes(CSharpCodeBuilder builder, SemanticReadModel readModel, LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        var reducer = located.Slice.Reducers.SingleOrDefault(candidate => candidate.ReadModel == readModel.Id);
        if (reducer is null || !context.SelfReduces(reducer.ReadModel)) return;
        if (reducer.From is { } filter)
        {
            SemanticObserverFilterRendering.Attribute(builder, filter, context);
        }
        if (context.PinnedObserverId(readModel.Id) is { } observerId)
        {
            // A migrated model keeps the previous classic reducer's observer, so Chronicle never starts a new one.
            builder.Attribute($"global::Cratis.Chronicle.Reducers.ReducerAttribute({CSharpCodeBuilder.StringLiteral(observerId)})");
        }
    }

    static string Declaration(SemanticReadModel readModel, LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        var types = new SemanticTypeSystem(context);
        var queries = located.Slice.Queries.Where(query => query.ReadModel == readModel.Id && !context.UnimplementedQueries.ContainsKey(query.Id)).ToArray();
        var projection = context.Projections.Values.SingleOrDefault(candidate => candidate.ReadModel == readModel.Id);
        if (projection is { Scope: null })
        {
            var transition = projection.Transitions.Single();
            var @event = context.Events[transition.EventContract];
            return $"public record {Identifiers.ToPascalCase(readModel.Name)}({Parameters(readModel, transition, @event, types, queries.FirstOrDefault(query => query.Cardinality == SemanticQueryCardinality.ZeroOrOne))})";
        }

        var rendering = new ReadModelParameterRendering(located.Slice.Reducers.Any(reducer => reducer.ReadModel == readModel.Id));
        if (projection is not null && SemanticModelBoundProjectionRenderer.Expresses(projection, readModel, context))
        {
            rendering = rendering with { Attributes = property => SemanticModelBoundProjectionRenderer.ParameterAttributes(projection, property, context) };
        }
        return ModelDeclaration(readModel, types, queries, rendering);
    }

    static void ConfigurePerformerImports(CSharpCodeBuilder builder, LocatedSemanticSlice located, SemanticApplicationContext context)
    {
        if (located.Slice.Queries.Any(query => IsAdmittedLivePerformer(query, context)))
        {
            builder.Using("System.Reactive.Linq");
        }
    }

    static bool IsAdmittedLivePerformer(SemanticKeyedQuery query, SemanticApplicationContext context)
    {
        if (!context.PerformedQueries.Contains(query.Id)) return false;
        if (query is not { Delivery: SemanticQueryDelivery.Live, Cardinality: SemanticQueryCardinality.Many }) return false;
        return SemanticImplementationAdmission.AdmitPerformer(context, query).Reason is null;
    }

    static void RenderPerformedQuery(CSharpCodeBuilder builder, SemanticKeyedQuery query, string readModelName, string methodName, SemanticTypeSystem types, SemanticApplicationContext context)
    {
        var returnType = SemanticQueryContextRuntime.ReturnType(query, readModelName);
        var admission = SemanticImplementationAdmission.AdmitPerformer(context, query);
        if (admission is { Reason: null, Requirement: { } requirement, Body: { } body })
        {
            SemanticQueryContextRuntime.Render(builder, query, readModelName, methodName, returnType, types, requirement, body, context);
            return;
        }

        SemanticQueryContextRuntime.RenderGap(builder, query, context, admission);
    }

    static void RenderObservableLookup(CSharpCodeBuilder builder, string readModelName, string declaration, string predicate, SemanticKeyedQuery query, SemanticTypeSystem types, SemanticApplicationContext context)
    {
        // Adapt both sides without eagerly subscribing: Arc's subscription owns Chronicle's observation lifetime.
        builder.OpenBlock(declaration);
        new SemanticCallerQueryRendering(query, types, context).BindArgument(builder);
        builder.Line($"var instances = readModels.Observe<{readModelName}>(instance => {predicate});")
            .Line($"return global::System.Reactive.Subjects.Subject.Create<{readModelName}?>(")
            .Line($"    global::System.Reactive.Observer.Create<{readModelName}?>(instance => instances.OnNext(instance is null ? [] : [instance]), instances.OnError, instances.OnCompleted),")
            .Line("    global::System.Reactive.Linq.Observable.Select(instances, values => global::System.Linq.Enumerable.FirstOrDefault(values)));")
            .EndBlock();
    }

    static void RenderCollectionQuery(CSharpCodeBuilder builder, SemanticKeyedQuery query, SemanticReadModel readModel, SemanticTypeSystem types, SemanticApplicationContext context)
    {
        var observable = query is { Cardinality: SemanticQueryCardinality.Many, Delivery: SemanticQueryDelivery.Live };
        var filters = query.Filters.Select(filter => RenderFilter(filter, readModel, types, observable)).ToArray();
        IEnumerable<string> key = query.Argument is { } argument ? [KeyParameter(argument, types)] : [];
        var parameters = key.Concat(filters.Select(filter => filter.Parameter))
            .Prepend("global::Cratis.Chronicle.ReadModels.IReadModels readModels")
            .ToArray();
        var predicates = KeyPredicates(query, readModel, types).Concat(filters.Select(filter => filter.Predicate)).ToArray();
        var readModelName = Identifiers.ToPascalCase(readModel.Name);
        var methodName = context.MemberNames.Query(query);
        var whereClock = SemanticQueryWhereRendering.UsesClock(query);
        if (observable && query.Where is not null)
        {
            RenderLiveWhereQuery(builder, query, readModel, methodName, parameters, FilterExpression(predicates), filters, context);
            return;
        }
        if (query.Where is not null)
        {
            predicates = [.. predicates, $"instance.{SemanticQueryWhereRendering.MatchName(methodName)}({SemanticQueryWhereRendering.MatchArguments(query)})"];
        }

        var filterExpression = FilterExpression(predicates);

        if (query.Tones is null && query.Where is not null)
        {
            RenderWhereQuery(builder, query, readModelName, methodName, parameters, filterExpression, filters, whereClock, context);
            return;
        }

        if (query.Tones is not null)
        {
            RenderToneQuery(builder, query, readModel, parameters, filterExpression, filters, context);
            return;
        }

        // A snapshot search returns a queryable so Arc pages the filtered result; every other snapshot keeps its enumerable shape.
        var searchable = !observable && query.Filters.Any(filter => filter.Match is not null);
        var filtered = $"global::System.Linq.Enumerable.Where(await readModels.GetInstances<{readModelName}>(), {filterExpression})";
        var expression = observable ? $"readModels.Observe<{readModelName}>({filterExpression})" : SnapshotExpression(filtered, searchable);
        var returnType = observable
            ? $"global::System.Reactive.Subjects.ISubject<global::System.Collections.Generic.IEnumerable<{readModelName}>>"
            : SnapshotReturnType(readModelName, searchable);
        builder.BeginMember(parameters);
        new SemanticCallerQueryRendering(query, types, context).Member(
            builder,
            $"public static {returnType} {methodName}({string.Join(", ", parameters)})",
            GuardRequiredFilters(expression, filters, readModelName, methodName));
        builder.EndMember(parameters);
    }

    static string FilterExpression(string[] predicates) => predicates.Length == 0 ? string.Empty : $"instance => {string.Join(" && ", predicates)}";

    static void RenderLiveWhereQuery(CSharpCodeBuilder builder, SemanticKeyedQuery query, SemanticReadModel readModel, string methodName, string[] parameters, string filterExpression, RenderedQueryFilter[] filters, SemanticApplicationContext context)
    {
        var readModelName = Identifiers.ToPascalCase(readModel.Name);
        var clock = SemanticQueryCalendarSupport.UsesClock(query);
        if (clock)
        {
            IEnumerable<string> services = ["global::Cratis.Arc.Calendar.IClockBoundaries boundaries", "global::Cratis.Arc.Tenancy.ITenantIdAccessor tenants"];
            if (SemanticQueryCalendarRendering.ZonesParameter(query, context) is { } zones) services = services.Append(zones);

            parameters = [.. WithServices(parameters, services)];
        }

        var items = $"global::System.Collections.Generic.IEnumerable<{readModelName}>";
        var kept = $"global::System.Linq.Enumerable.Where(rows, row => row.{SemanticQueryWhereRendering.MatchName(methodName)}({SemanticQueryWhereRendering.MatchArguments(query)}))";
        if (query.Tones is { } tone)
        {
            var apply = SemanticQueryToneRendering.ApplyName(methodName);
            kept = $"global::System.Linq.Enumerable.Select({kept}, row => row.{apply}({(SemanticQueryToneRendering.UsesClock(tone) ? "reading.Today" : string.Empty)}))";
        }
        var result = $"global::System.Linq.Enumerable.ToArray({kept})";

        builder.BeginMember(parameters).OpenBlock($"public static global::System.Reactive.Subjects.ISubject<{items}> {methodName}({string.Join(", ", parameters)})");
        new SemanticCallerQueryRendering(query, new(context), context).BindArgument(builder);
        if (clock) SemanticQueryCalendarRendering.BindZone(builder, query, context);
        builder.Line($"var instances = readModels.Observe<{readModelName}>({filterExpression});");
        if (clock)
        {
            var zone = SemanticQueryCalendarRendering.Zone(query, context);
            var next = SemanticQueryWhereRendering.NextBoundary(query, methodName);
            builder.Line("var tenant = tenants.Current;")
                .Line($"var calendar = global::System.Reactive.Linq.Observable.Defer(() => global::System.Reactive.Threading.Tasks.TaskObservableExtensions.ToObservable(boundaries.Begin(tenant, {zone}, global::System.Threading.CancellationToken.None).AsTask()));")
                .Line($"var results = global::System.Reactive.Linq.Observable.SelectMany(calendar, boundary => global::Cratis.Arc.Calendar.ClockBoundarySubjectExtensions.ReevaluateAtBoundaries(instances, boundary, (rows, reading) => new global::Cratis.Arc.Calendar.ClockEvaluation<{items}>({result}, {next})));");
        }
        else
        {
            builder.Line($"var results = global::System.Reactive.Linq.Observable.Select(instances, rows => ({items}){result});");
        }

        var subject = $"global::System.Reactive.Subjects.Subject.Create<{items}>(instances, results)";
        builder.Line($"return {GuardRequiredFilters(subject, filters, readModelName, methodName)};");
        SemanticQueryWhereRendering.RenderBoundaries(builder, query, readModel, methodName, context);
        builder.EndBlock().EndMember(parameters);
    }

    static void RenderToneQuery(CSharpCodeBuilder builder, SemanticKeyedQuery query, SemanticReadModel readModel, string[] parameters, string filterExpression, RenderedQueryFilter[] filters, SemanticApplicationContext context)
    {
        var readModelName = Identifiers.ToPascalCase(readModel.Name);
        var methodName = context.MemberNames.Query(query);
        var apply = SemanticQueryToneRendering.ApplyName(methodName);
        var toneClock = SemanticQueryToneRendering.UsesClock(query.Tones!);
        var clock = toneClock;
        var observable = query.Delivery == SemanticQueryDelivery.Live;
        var items = $"global::System.Collections.Generic.IEnumerable<{readModelName}>";
        string Guarded(string expression) => GuardRequiredFilters(expression, filters, readModelName, methodName);

        // The clock services and the observable shape come from Arc, which also re-emits a live query at the next local midnight.
        if (observable)
        {
            var source = $"readModels.Observe<{readModelName}>({filterExpression})";
            if (!clock)
            {
                builder.BeginMember(parameters).OpenBlock($"public static global::System.Reactive.Subjects.ISubject<{items}> {methodName}({string.Join(", ", parameters)})");
                new SemanticCallerQueryRendering(query, new(context), context).BindArgument(builder);
                builder.Line($"var instances = {source};")
                    .Line($"return {Guarded($"global::System.Reactive.Subjects.Subject.Create<{items}>(instances, global::System.Reactive.Linq.Observable.Select(instances, rows => global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select(rows, row => row.{apply}()))))")};")
                    .EndBlock()
                    .EndMember(parameters);
                return;
            }

            IEnumerable<string> liveServices = ["global::Cratis.Arc.Calendar.IClockBoundaries boundaries", "global::Cratis.Arc.Tenancy.ITenantIdAccessor tenants"];
            if (SemanticQueryCalendarRendering.ZonesParameter(query, context) is { } liveZones) liveServices = liveServices.Append(liveZones);
            string[] live = [.. WithServices(parameters, liveServices)];

            // Arc's query analyzer accepts a synchronous ISubject, so the boundary context begins when the first subscriber arrives.
            var reevaluate = $"global::System.Reactive.Linq.Observable.SelectMany(global::System.Reactive.Linq.Observable.Defer(() => global::System.Reactive.Threading.Tasks.TaskObservableExtensions.ToObservable(boundaries.Begin(tenants.Current, {SemanticQueryCalendarRendering.Zone(query, context)}, global::System.Threading.CancellationToken.None).AsTask())), boundary => global::Cratis.Arc.Calendar.ClockBoundarySubjectExtensions.ReevaluateAtBoundaries(instances, boundary, (rows, reading) => new global::Cratis.Arc.Calendar.ClockEvaluation<{items}>(global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select(rows, row => row.{apply}(reading.Today))), global::Cratis.Arc.Calendar.LocalDateChanges.NextLocalDateChange(reading.Zone, reading.Instant))))";
            builder.BeginMember(live).OpenBlock($"public static global::System.Reactive.Subjects.ISubject<{items}> {methodName}({string.Join(", ", live)})");
            new SemanticCallerQueryRendering(query, new(context), context).BindArgument(builder);
            SemanticQueryCalendarRendering.BindZone(builder, query, context);
            builder.Line($"var instances = {source};")
                .Line($"return {Guarded($"global::System.Reactive.Subjects.Subject.Create<{items}>(instances, {reevaluate})")};")
                .EndBlock()
                .EndMember(live);
            return;
        }

        var snapshot = filterExpression.Length == 0
            ? $"await readModels.GetInstances<{readModelName}>()"
            : $"global::System.Linq.Enumerable.Where(await readModels.GetInstances<{readModelName}>(), {filterExpression})";
        clock |= SemanticQueryWhereRendering.UsesClock(query);
        var all = clock ? [.. WithServices(parameters, SnapshotClockServices(query, context))] : parameters;
        builder.BeginMember(all).OpenBlock($"public static async global::System.Threading.Tasks.Task<{items}> {methodName}({string.Join(", ", all)})");
        new SemanticCallerQueryRendering(query, new(context), context).BindArgument(builder);
        if (clock)
        {
            SemanticQueryCalendarRendering.BindZone(builder, query, context);
            builder.Line($"var reading = await calendar.Read(time.GetUtcNow(), tenants.Current, {SemanticQueryCalendarRendering.Zone(query, context)}, global::System.Threading.CancellationToken.None);");
        }

        builder.Line($"return {Guarded($"global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select({snapshot}, row => row.{apply}({(toneClock ? "reading.Today" : string.Empty)})))")};")
            .EndBlock()
            .EndMember(all);
    }

    static void RenderWhereQuery(CSharpCodeBuilder builder, SemanticKeyedQuery query, string readModelName, string methodName, string[] parameters, string filterExpression, RenderedQueryFilter[] filters, bool clock, SemanticApplicationContext context)
    {
        var searchable = filters.Length > 0 && query.Filters.Any(filter => filter.Match is not null);
        var all = clock ? [.. WithServices(parameters, SnapshotClockServices(query, context))] : parameters;
        var filtered = $"global::System.Linq.Enumerable.Where(await readModels.GetInstances<{readModelName}>(), {filterExpression})";
        builder.BeginMember(all).OpenBlock($"public static {SnapshotReturnType(readModelName, searchable)} {methodName}({string.Join(", ", all)})");
        new SemanticCallerQueryRendering(query, new(context), context).BindArgument(builder);
        if (clock)
        {
            SemanticQueryCalendarRendering.BindZone(builder, query, context);
            builder.Line($"var reading = await calendar.Read(time.GetUtcNow(), tenants.Current, {SemanticQueryCalendarRendering.Zone(query, context)}, global::System.Threading.CancellationToken.None);");
        }

        builder.Line($"return {GuardRequiredFilters(SnapshotExpression(filtered, searchable), filters, readModelName, methodName)};")
            .EndBlock()
            .EndMember(all);
    }

    static string SnapshotExpression(string filtered, bool searchable) =>
        searchable ? $"global::System.Linq.Queryable.AsQueryable({filtered})" : filtered;

    static string SnapshotReturnType(string readModelName, bool searchable) =>
        searchable
            ? $"async global::System.Threading.Tasks.Task<global::System.Linq.IQueryable<{readModelName}>>"
            : $"async global::System.Threading.Tasks.Task<global::System.Collections.Generic.IEnumerable<{readModelName}>>";

    static string KeyParameter(SemanticReadModelQueryArgument argument, SemanticTypeSystem types) =>
        argument.Source is null ? QueryArgument.For(argument, types).Parameter : SemanticCallerQueryRendering.Dependencies;

    static IEnumerable<string> KeyPredicates(SemanticKeyedQuery query, SemanticReadModel readModel, SemanticTypeSystem types) =>
        query.Argument is { } keyed
            ? [EqualityPredicate(new(keyed.Type, readModel.Properties.Single(property => property.Id == query.KeyProperty), QueryArgument.For(keyed, types)), types)]
            : [];

    static string EqualityPredicate(QueryEquality equality, SemanticTypeSystem types) =>
        $"global::System.Collections.Generic.EqualityComparer<{types.Type(equality.Type with { IsOptional = equality.Type.IsOptional || equality.Property.Type.IsOptional })}>.Default.Equals(instance.{Identifiers.ToPascalCase(equality.Property.Name)}, {equality.Argument.Name})";

    // C# requires every parameter with a default to follow the required ones, so the services go before the optional query filters.
    static IEnumerable<string> WithServices(IEnumerable<string> parameters, IEnumerable<string> services)
    {
        var all = parameters.ToArray();
        return all.Where(parameter => !Optional(parameter)).Concat(services).Concat(all.Where(Optional));
    }

    static bool Optional(string parameter) => parameter.EndsWith(" = null", StringComparison.Ordinal);

    static IEnumerable<string> SnapshotClockServices(SemanticKeyedQuery query, SemanticApplicationContext context)
    {
        IEnumerable<string> services = ["global::Cratis.Arc.Calendar.IApplicationCalendar calendar", "global::Cratis.Arc.Tenancy.ITenantIdAccessor tenants", "global::System.TimeProvider time"];
        return SemanticQueryCalendarRendering.ZonesParameter(query, context) is { } zones ? services.Append(zones) : services;
    }

    static RenderedQueryFilter RenderFilter(SemanticQueryFilter filter, SemanticReadModel readModel, SemanticTypeSystem types, bool expressionTree = false)
    {
        if (filter.Match is { } match) return RenderSearchFilter(filter, match, readModel, expressionTree);

        var argument = QueryArgument.For(new(filter.Id, filter.Name, filter.Type), types);
        var property = readModel.Properties.Single(property => property.Id == filter.Property);
        var equality = EqualityPredicate(new(filter.Type, property, argument), types);

        // Arc treats plain reference parameters as implicitly optional. Match its required-by
        // rejection explicitly for text.
        return new(
            argument.Parameter + (filter.Type.IsOptional ? " = null" : string.Empty),
            filter.Type.IsOptional ? $"({argument.Name} {(expressionTree ? "== null" : "is null")} || {equality})" : equality,
            !filter.Type.IsOptional && argument.Type == "string" ? argument : null);
    }

    // The search text is a plain string even over a concept: empty or omitted matches everything, and the comparison folds to invariant lower case and compares ordinally.
    static RenderedQueryFilter RenderSearchFilter(SemanticQueryFilter filter, SemanticCondition match, SemanticReadModel readModel, bool expressionTree)
    {
        var name = Identifiers.EscapeKeyword(Identifiers.ToCamelCase(filter.Name));

        return new(
            $"string? {name}{(filter.Type.IsOptional ? " = null" : string.Empty)}",
            $"(string.IsNullOrEmpty({name}) || {SearchCondition(match, filter, name, readModel, expressionTree)})",
            null);
    }

    static string SearchCondition(SemanticCondition condition, SemanticQueryFilter filter, string name, SemanticReadModel readModel, bool expressionTree) => condition switch
    {
        SemanticLogicalCondition logical =>
            $"({SearchCondition(logical.Left, filter, name, readModel, expressionTree)} {(logical.Operator == SemanticLogicalOperator.And ? "&&" : "||")} {SearchCondition(logical.Right, filter, name, readModel, expressionTree)})",
        SemanticComparison comparison => SearchComparison(comparison, name, readModel, expressionTree),
        _ => throw new InvalidOperationException("A search filter admits only comparisons joined by and or or.")
    };

    static string SearchComparison(SemanticComparison comparison, string name, SemanticReadModel readModel, bool expressionTree)
    {
        var property = readModel.Properties.Single(property => property.Id == comparison.Left.Property);
        var member = $"instance.{Identifiers.ToPascalCase(property.Name)}";
        var text = property.Type.Kind == SemanticTypeReferenceKind.Concept ? $"{member}.Value" : member;
        var method = comparison.Operator == SemanticComparisonOperator.Contains ? "Contains" : "StartsWith";

        // A missing property never matches; expression trees cannot hold an `is not null` pattern.
        return $"({member} {(expressionTree ? "!= null" : "is not null")} && {text}.ToLowerInvariant().{method}({name}.ToLowerInvariant(), global::System.StringComparison.Ordinal))";
    }

    static string GuardRequiredFilters(string expression, IEnumerable<RenderedQueryFilter> filters, string readModelName, string methodName)
    {
        foreach (var guard in filters.Select(filter => filter.RequiredGuard).OfType<QueryArgument>().Reverse())
        {
            expression = $"{guard.Name} is null ? throw new global::Cratis.Arc.Queries.ModelBound.MissingArgumentForQuery(nameof({guard.Name}), typeof({guard.Type}), $\"{{typeof({readModelName}).FullName}}.{methodName}\") : {expression}";
        }

        return expression;
    }

    sealed record RenderedQueryFilter(string Parameter, string Predicate, QueryArgument? RequiredGuard);

    sealed record QueryEquality(SemanticTypeReference Type, SemanticProperty Property, QueryArgument Argument);

    sealed record QueryArgument(string Name, string Type)
    {
        public string Parameter => $"{Type} {Name}";

        public static QueryArgument For(SemanticReadModelQueryArgument argument, SemanticTypeSystem types) =>
            new(Identifiers.EscapeKeyword(Identifiers.ToCamelCase(argument.Name)), types.Type(argument.Type));
    }
}
