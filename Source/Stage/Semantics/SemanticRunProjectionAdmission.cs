// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.Projections;

namespace Cratis.Stage.Semantics;

internal static partial class SemanticRunProjectionAdmission
{
    const string JoinIdentityRefusal = "A join's event-source identity must have the joined key's value type and enumeration values.";

    [GeneratedRegex(@"\A[\w ._/:*+-]*\z", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex FluentTextLiteral { get; }

    internal static SemanticUnsupportedCapability? Check(SemanticExecutionPlan plan, SemanticSpecification specification, IEnumerable<SemanticId> reachableEvents) =>
        RequiredLookupRefusal(plan, specification) ?? CheckProjections(plan, specification, reachableEvents);

    internal static SemanticUnsupportedCapability? CheckFact(SemanticExecutionPlan plan, SemanticSpecificationEvent fact, DateTimeOffset? occurrence)
    {
        // Reuse the same concrete source/key checks as fixture admission before a reaction fact is appended.
        // The append is the fixture's one action, so an authored occurrence admits projections that map it.
        var fixture = new SemanticSpecification(fact.EventContract, "Reaction production", [], [], null, [], [], [], [])
        {
            WhenAppended = new(fact.EventContract, fact.Values) { EventSource = fact.EventSource, Route = fact.Route },
            GivenClock = occurrence?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
        };

        return Check(plan, fixture, [fact.EventContract]);
    }

    // An empty-world assertion must not turn an unadmitted required lookup into a pass.
    static SemanticUnsupportedCapability? RequiredLookupRefusal(SemanticExecutionPlan plan, SemanticSpecification specification) =>
        specification.ThenQueries.Select(assertion => plan.Queries.GetValueOrDefault(assertion.Query))
            .Where(query => query is { Cardinality: SemanticQueryCardinality.One })
            .Select(query => SemanticPlanAdmission.Check(plan, query!.Id))
            .FirstOrDefault(refusal => refusal is not null);

    static SemanticUnsupportedCapability? CheckProjections(SemanticExecutionPlan plan, SemanticSpecification specification, IEnumerable<SemanticId> reachableEvents)
    {
        var reachable = reachableEvents.ToHashSet();
        return CheckRequestedProjections(plan, specification, reachable) ??
            CheckSeededReadModels(plan, specification) ??
            CheckAssertedReadModels(plan, specification) ??
            CheckAssertedQueries(plan, specification);
    }

    static SemanticUnsupportedCapability? CheckRequestedProjections(SemanticExecutionPlan plan, SemanticSpecification specification, HashSet<SemanticId> reachable)
    {
        // Match the reference projector's identity order, not the plan dictionary's hash order.
        var requested = plan.Projections.Values.Where(value => value.Target != SemanticProjectionTargetKind.Event && IsRequested(plan, specification, value, reachable))
            .OrderBy(value => value.Id.ToString(), StringComparer.Ordinal).ToArray();
        var duplicate = requested.Select(projection => projection.ReadModel).FirstOrDefault(id => plan.Projections.Values.Count(projection => projection.Target != SemanticProjectionTargetKind.Event && projection.ReadModel == id) > 1);
        if (duplicate.IsSet)
        {
            return new(StageExecutionCapability.Projection, duplicate.ToString(), "A per-run read model needs exactly one projection.");
        }
        foreach (var projection in requested)
        {
            if (AuthorsExplicitNestedNull(specification))
            {
                return new(
                    StageExecutionCapability.Projection,
                    projection.Id.ToString(),
                    "A composite or collection value authors an explicit null member; the typed per-run models cannot tell it from an absent member.");
            }

            var reason = Rejection(plan, projection, plan.ReadModels[projection.ReadModel], specification, reachable);
            if (reason is not null)
            {
                return new(StageExecutionCapability.Projection, projection.Id.ToString(), reason);
            }
        }

        return null;
    }

    static bool IsRequested(SemanticExecutionPlan plan, SemanticSpecification specification, SemanticProjection value, HashSet<SemanticId> reachable) =>
        specification.GivenReadModels.Any(state => state.ReadModel == value.ReadModel) ||
        specification.ThenReadModels.Any(state => state.ReadModel == value.ReadModel) ||
        specification.ThenAbsentReadModels.Any(state => state.ReadModel == value.ReadModel) ||
        specification.ThenQueries.Any(query => plan.Queries.TryGetValue(query.Query, out var target) && target.ReadModel == value.ReadModel) ||
        reachable.Any(eventContract => SemanticProjectionObservation.Observes(value, eventContract));

    static SemanticUnsupportedCapability? CheckSeededReadModels(SemanticExecutionPlan plan, SemanticSpecification specification)
    {
        foreach (var seed in specification.GivenReadModels.GroupBy(seed => (seed.ReadModel, seed.Key)).Select(group => group.Last()))
        {
            if (!plan.ReadModels.TryGetValue(seed.ReadModel, out var model))
            {
                return new(StageExecutionCapability.GivenReadModel, seed.ReadModel.ToString(), "The seeded read model is not in the plan.");
            }
            if (plan.Projections.Values.Any(projection => projection.ReadModel == seed.ReadModel) &&
                (model.Properties.Any(property => seed.Values.All(value => value.TargetProperty != property.Id || value.Value is SemanticNullValue)) ||
                    !SeedKeyMatches(model, seed)))
            {
                return new(StageExecutionCapability.GivenReadModel, seed.ReadModel.ToString(), "A projected read-model seed requires every scalar property and an identifier equal to its key; partial state cannot preserve property presence through the concrete scenario.");
            }
        }

        return null;
    }

    static SemanticUnsupportedCapability? CheckAssertedReadModels(SemanticExecutionPlan plan, SemanticSpecification specification)
    {
        var assertedModels = specification.ThenReadModels.Select(assertion => assertion.ReadModel)
            .Concat(specification.ThenAbsentReadModels.Select(assertion => assertion.ReadModel));
        foreach (var readModel in assertedModels)
        {
            if (!plan.ReadModels.ContainsKey(readModel) || !SemanticRunAdmission.HasReadModelProvider(plan, specification, readModel))
            {
                return new(StageExecutionCapability.Projection, readModel.ToString(), "The asserted read model has no projection in this run.");
            }
        }

        return null;
    }

    static SemanticUnsupportedCapability? CheckAssertedQueries(SemanticExecutionPlan plan, SemanticSpecification specification)
    {
        var emptyQuery = IsEmptyQuerySpecification(specification);

        foreach (var assertion in specification.ThenQueries)
        {
            if (emptyQuery && plan.Queries.ContainsKey(assertion.Query)) continue;
            if (!QueryAdmitted(plan, specification, assertion.Query))
            {
                return new(StageExecutionCapability.Query, assertion.Query.ToString(), "Only optional snapshot queries by read-model identifier are admitted.");
            }
        }
        return null;
    }

    static bool IsEmptyQuerySpecification(SemanticSpecification specification) =>
        specification.When is null && specification.WhenAppended is null && specification.GivenEvents.IsEmpty &&
        specification.GivenReadModels.IsEmpty && specification.ThenQueries.Length == 1 && specification.ThenQueries[0].Results.IsEmpty;

    static bool QueryAdmitted(SemanticExecutionPlan plan, SemanticSpecification specification, SemanticId queryId) =>
        plan.Queries.TryGetValue(queryId, out var query) &&
        plan.ReadModels.TryGetValue(query.ReadModel, out var model) &&
        (!query.Filters.IsEmpty || query.Tones is not null || query.Where is not null || (query.Cardinality == SemanticQueryCardinality.ZeroOrOne && QueryKeyMatches(model, query))) &&
        (plan.Projections.Values.Any(projection => projection.ReadModel == query.ReadModel) || specification.GivenReadModels.Any(seed => seed.ReadModel == query.ReadModel));

    static bool AuthorsExplicitNestedNull(SemanticSpecification specification) =>
        specification.GivenEvents.SelectMany(given => given.Values)
            .Concat(specification.WhenAppended?.Values ?? [])
            .Concat(specification.When?.Values ?? [])
            .Concat(specification.GivenReadModels.SelectMany(seed => seed.Values))
            .Any(value => HasNestedNull(value.Value));

    static bool HasNestedNull(SemanticValue value) => value switch
    {
        SemanticArrayValue array => array.Values.Any(element => element is SemanticNullValue || HasNestedNull(element)),
        SemanticCompositeValue composite => composite.Properties.Any(property => property.Value is SemanticNullValue || HasNestedNull(property.Value)),
        _ => false
    };

    static string? ShapeRejection(SemanticReadModel readModel, SemanticProjectionScope? scope)
    {
        var identifiers = readModel.Properties.Where(property => property.IsIdentifier).ToArray();
        if (identifiers.Length > 1)
        {
            return scope is null ? "Composite read-model keys require a scoped projection." : null;
        }
        if (identifiers.Length != 1 || identifiers[0].Type.IsOptional)
        {
            return "Per-run projections need one required identifier.";
        }
        return !IsScalar(identifiers[0].Type) || identifiers[0].Type.IsCollection
            ? "Per-run projections need a scalar, non-collection identifier."
            : null;
    }

    static bool IsScalar(SemanticTypeReference type) =>
        type.Kind is SemanticTypeReferenceKind.Primitive or SemanticTypeReferenceKind.Concept;

    static string? Rejection(SemanticExecutionPlan plan, SemanticProjection projection, SemanticReadModel readModel, SemanticSpecification specification, HashSet<SemanticId> reachable)
    {
        if (SemanticKeyedRootJoinOrdering.Divergence([projection], specification) is { } orderingReason) return orderingReason;
        if (NamingRejection(plan, projection, readModel) is { } naming) return naming;
        if (readModel.Properties.Count(property => property.IsIdentifier) > 1)
        {
            return CompositeProjectionRejection(plan, specification, projection, reachable);
        }

        return IdentifierRejection(plan, projection, readModel, specification, reachable);
    }

    static string? NamingRejection(SemanticExecutionPlan plan, SemanticProjection projection, SemanticReadModel readModel)
    {
        if (ProjectionReferencedEventNamesAreUnique.Contracts(projection)
            .Any(id => plan.Events.TryGetValue(id, out var @event) && !SemanticRunAdmission.RuntimePropertyNamesAreUnique(@event.Properties)))
        {
            return "A projection references an event whose property names are not unique under case-insensitive runtime JSON binding.";
        }
        if (ProjectionReferencedEventNamesAreUnique.Contracts(projection)
            .Any(id => plan.Events.TryGetValue(id, out var @event) &&
                @event.Properties.Any(property => !ChronicleEventPropertyNameIsSafe.Check(property.Name))))
        {
            return "An event property name collides with Chronicle expression syntax.";
        }
        if (readModel.Properties.Concat(ProjectionReferencedEventNamesAreUnique.Contracts(projection).Where(plan.Events.ContainsKey).SelectMany(id => plan.Events[id].Properties))
            .Any(property => !SemanticStructuredTypes.HasFiniteShape(plan, property.Type)))
        {
            return "A recursive composite type cannot be materialized as a runtime type.";
        }
        if (ShapeRejection(readModel, projection.Scope) is { } shape)
        {
            return shape;
        }
        if (readModel.Properties.Any(ChronicleReadModelPropertyNamesAreSafe.CollidesWithRootDocumentKey))
        {
            return "A non-identifier read-model property named Id collides with Chronicle's document key.";
        }
        if (!ChronicleReadModelPropertyNamesAreSafe.Check(readModel.Properties))
        {
            return "A read-model property name collides with Chronicle's property paths or another generated property.";
        }
        if (!SemanticRunAdmission.RuntimePropertyNamesAreUnique(readModel.Properties))
        {
            return "Read-model property names are not unique under case-insensitive runtime JSON binding.";
        }

        return null;
    }

    static string? IdentifierRejection(SemanticExecutionPlan plan, SemanticProjection projection, SemanticReadModel readModel, SemanticSpecification specification, HashSet<SemanticId> reachable)
    {
        var identifier = readModel.Properties.Single(property => property.IsIdentifier);
        var primitive = identifier.Type.Kind == SemanticTypeReferenceKind.Concept
            ? plan.Model.Application.Concepts.Single(concept => concept.Id == identifier.Type.Target).Primitive : identifier.Type.Primitive;
        if (primitive is not (SemanticPrimitiveType.Uuid or SemanticPrimitiveType.Text))
        {
            return "A per-run projection's identifier must be a text or UUID key.";
        }

        return projection.Scope is { } scope
            ? ScopedRejection(plan, projection, scope, readModel, specification, reachable)
            : FlatRejection(plan, projection, readModel, specification);
    }

    static string? ScopedRejection(SemanticExecutionPlan plan, SemanticProjection projection, SemanticProjectionScope scope, SemanticReadModel readModel, SemanticSpecification specification, HashSet<SemanticId> reachable)
    {
        return ScopeFeatureRejection(plan, scope, readModel, specification, reachable) ??
            ScopeKeyRejection(plan, scope, readModel, specification, reachable) ??
            ScopeLoweringRejection(plan, projection, scope, readModel, specification, reachable);
    }

    static string? ScopeFeatureRejection(SemanticExecutionPlan plan, SemanticProjectionScope scope, SemanticReadModel readModel, SemanticSpecification specification, HashSet<SemanticId> reachable)
    {
        if (scope.Children.Any(child => ChildNullMappings(plan, child.Scope)))
        {
            return "An optional child source or null literal cannot preserve the distinction between a missing member and an explicit null in Chronicle's typed child instances.";
        }
        if ((!scope.Children.IsEmpty || !scope.Joins.IsEmpty) && specification.GivenReadModels.Any(seed => seed.ReadModel == readModel.Id))
        {
            return "Structured projection fixtures with children or joins are not admitted: replacing parent history must also replace child and join history.";
        }
        var rejection = SemanticScopedProjectionSupport.Rejection(scope, new SemanticApplicationContext(plan), readModel.Properties);
        if (rejection is not null)
        {
            return $"The spec runner cannot execute this projection shape: {rejection}";
        }
        if (HasProductOutsideFrom(scope))
        {
            return "A join or child level adds or subtracts a product of two event values (ESM v29); only a root from block can carry the product on its event.";
        }
        if (ProductRejection(plan, scope, readModel, reachable) is { } product)
        {
            return $"A projection adds or subtracts a product of two event values (ESM v29) that cannot be carried on the event: {product}.";
        }

        return null;
    }

    static string? ScopeKeyRejection(SemanticExecutionPlan plan, SemanticProjectionScope scope, SemanticReadModel readModel, SemanticSpecification specification, HashSet<SemanticId> reachable)
    {
        var identifier = readModel.Properties.Single(property => property.IsIdentifier).Type;
        if (scope.Removals.Any(removal => !RemovalKeySupported(plan, removal, identifier)))
        {
            return "A per-run removal key must be the event source or one required scalar event property with the identifier's value type.";
        }

        return ScopedEventSourceKeysMatch(plan, scope, specification, reachable, identifier)
            ? null
            : "A scoped event-source key must have the read-model identifier's value type and enumeration values.";
    }

    static bool ScopedEventSourceKeysMatch(SemanticExecutionPlan plan, SemanticProjectionScope scope, SemanticSpecification specification, HashSet<SemanticId> reachable, SemanticTypeReference identifier)
    {
        if (scope.Every is { SubscribesToAllEvents: true })
        {
            return !reachable.Any(eventContract => !scope.Removals.Any(removal => removal.EventContract == eventContract &&
                removal.Key is SemanticProjectionValueKey { Value: SemanticProjectionEventProperty }) &&
                !ScopedKeysMatch(plan, specification, eventContract, identifier));
        }

        var sourceKeyedRemovals = scope.Removals.Where(removal => removal.Key is SemanticProjectionValueKey { Value: SemanticProjectionEventSourceIdentity });
        return !scope.From.Where(from => from.Key is SemanticProjectionValueKey { Value: SemanticProjectionEventSourceIdentity })
            .Select(from => from.EventContract).Concat(sourceKeyedRemovals.Select(removal => removal.EventContract))
            .Any(eventContract => reachable.Contains(eventContract) && !ScopedKeysMatch(plan, specification, eventContract, identifier));
    }

    static string? ScopeLoweringRejection(SemanticExecutionPlan plan, SemanticProjection projection, SemanticProjectionScope scope, SemanticReadModel readModel, SemanticSpecification specification, HashSet<SemanticId> reachable)
    {
        if (HasUnsupportedOccurrenceScope(scope))
        {
            return "Event occurrence is not supported in join mappings or in every mappings on a scope with joins.";
        }

        var identifier = readModel.Properties.Single(property => property.IsIdentifier).Type;
        if (UnloweredConstruct(plan, projection, scope, readModel, specification, identifier) is { } construct)
        {
            return LoweringRefusal(plan, projection, readModel, specification, reachable, construct);
        }

        if (SemanticScopedProjectionSupport.ReadsOccurrence(scope) &&
            !SemanticSpecificationClock.TryGetOccurrence(specification, out _) && !SemanticSpecificationClock.TryGetViewOccurrence(specification, out _))
        {
            return "A projection mapping event occurrence requires an authored `given clock`.";
        }

        return scope.Joins.Any(join => !JoinIdentityMatches(plan, specification, join, readModel.Properties, childIdentity: null)) ||
            scope.Children.Any(child => !ChildJoinIdentitiesMatch(plan, specification, child, readModel.Properties))
            ? JoinIdentityRefusal
            : null;
    }

    static string? UnloweredConstruct(SemanticExecutionPlan plan, SemanticProjection projection, SemanticProjectionScope scope, SemanticReadModel readModel, SemanticSpecification specification, SemanticTypeReference identifier)
    {
        var properties = readModel.Properties;
        if (!projection.Transitions.IsEmpty) return $"the transition for event '{plan.Events[projection.Transitions[0].EventContract].Name}' in a scoped projection";
        if (scope.Removals.FirstOrDefault(removal => removal.ParentKey is not null) is { } parentRemoval)
            return $"the removal with a parent key for event '{plan.Events[parentRemoval.EventContract].Name}'";
        if (!scope.JoinRemovals.IsEmpty) return $"the join removal for event '{plan.Events[scope.JoinRemovals[0].EventContract].Name}'";
        if (!scope.Nested.IsEmpty) return $"the nested block for '{PropertyPath(plan, properties, [scope.Nested[0].Property])}'";

        return JoinMappingRejection(plan, scope, properties) ??
            scope.Children.Select(child => ChildRejection(plan, specification, child, properties, identifier)).FirstOrDefault(reason => reason is not null) ??
            EveryRejection(plan, scope, properties) ??
            scope.From.Select(RootFromRejection).FirstOrDefault(reason => reason is not null);

        string? RootFromRejection(SemanticProjectionFrom from)
        {
            var name = plan.Events[from.EventContract].Name;
            if (from.ParentKey is not null) return $"the parent key in the 'from {name}' block";
            if (!FromKeySupported(plan, specification, from, identifier)) return $"the key in the 'from {name}' block";
            return FromMappingRejection(plan, properties, from);
        }
    }

    static string? EveryRejection(SemanticExecutionPlan plan, SemanticProjectionScope scope, IReadOnlyList<SemanticProperty> properties) =>
        scope.Every is { } every && every.Mappings.FirstOrDefault(mapping => !EveryMappingSupported(mapping)) is { } mapping
            ? $"{MappingDescription(plan, properties, mapping)} in the '{(every.SubscribesToAllEvents ? "all" : "every")}' block"
            : null;

    static string? FromMappingRejection(SemanticExecutionPlan plan, IReadOnlyList<SemanticProperty> properties, SemanticProjectionFrom from, bool child = false) =>
        from.Mappings.FirstOrDefault(mapping => !MappingSupported(mapping) || (child && mapping.Operation == SemanticProjectionOperation.Clear)) is { } mapping
            ? $"{MappingDescription(plan, properties, mapping)} in the 'from {plan.Events[from.EventContract].Name}' block"
            : null;

    static string? JoinMappingRejection(SemanticExecutionPlan plan, SemanticProjectionScope scope, IReadOnlyList<SemanticProperty> properties)
    {
        foreach (var join in scope.Joins)
        {
            if (join.Mappings.FirstOrDefault(mapping => !MappingSupported(mapping) || mapping.Operation == SemanticProjectionOperation.Clear) is { } mapping)
                return $"{MappingDescription(plan, properties, mapping)} in the join for event '{plan.Events[join.EventContract].Name}'";
        }

        return null;
    }

    static string MappingDescription(SemanticExecutionPlan plan, IReadOnlyList<SemanticProperty> properties, SemanticProjectionMapping mapping)
    {
        var operation = mapping.Operation == SemanticProjectionOperation.SetOnce ? "set once" : mapping.Operation.ToString().ToLowerInvariant();
        return $"'{operation} {PropertyPath(plan, properties, mapping.Target)}'";
    }

    static string PropertyPath(SemanticExecutionPlan plan, IReadOnlyList<SemanticProperty> properties, IEnumerable<SemanticId> path)
    {
        var names = new List<string>();
        foreach (var id in path)
        {
            var property = properties.FirstOrDefault(candidate => candidate.Id == id);
            if (property is null)
            {
                names.Add("unknown property");
                break;
            }

            names.Add(property.Name);
            properties = plan.Model.Application.Types.SingleOrDefault(type => type.Id == property.Type.Target)?.Properties ?? [];
        }

        return string.Join('.', names);
    }

    static string LoweringRefusal(SemanticExecutionPlan plan, SemanticProjection projection, SemanticReadModel readModel, SemanticSpecification specification, HashSet<SemanticId> reachable, string construct)
    {
        var events = reachable.Where(id => SemanticProjectionObservation.Observes(projection, id))
            .Select(id => plan.Events[id].Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var reason = events.Length > 0
            ? $"it observes reachable {(events.Length == 1 ? "event" : "events")} {string.Join(", ", events.Select(name => $"'{name}'"))}"
            : ReadModelUse(specification, readModel);
        return $"Projection '{projection.Name}' cannot run {construct}. It is needed because {reason}.";
    }

    static string ReadModelUse(SemanticSpecification specification, SemanticReadModel readModel)
    {
        if (specification.GivenReadModels.Any(state => state.ReadModel == readModel.Id)) return $"the specification seeds read model '{readModel.Name}'";

        return specification.ThenReadModels.Any(state => state.ReadModel == readModel.Id) || specification.ThenAbsentReadModels.Any(state => state.ReadModel == readModel.Id)
            ? $"the specification asserts read model '{readModel.Name}'"
            : $"the specification queries read model '{readModel.Name}'";
    }

    // The reference evaluator does not define occurrence mapping semantics for these join scopes.
    static bool HasUnsupportedOccurrenceScope(SemanticProjectionScope scope) =>
        scope.Joins.Any(join => join.Mappings.Any(SemanticScopedProjectionSupport.IsOccurrence)) ||
        (!scope.Joins.IsEmpty && scope.Every?.Mappings.Any(SemanticScopedProjectionSupport.IsOccurrence) == true) ||
        scope.Children.Any(child => HasUnsupportedOccurrenceScope(child.Scope));

    static bool EveryMappingSupported(SemanticProjectionMapping mapping) =>
        mapping.Operation == SemanticProjectionOperation.Set && mapping.Target.Length == 1 &&
        (mapping.Source is SemanticProjectionEventSourceIdentity or SemanticProjectionLiteral || SemanticScopedProjectionSupport.IsOccurrence(mapping));

    static string? FlatRejection(SemanticExecutionPlan plan, SemanticProjection projection, SemanticReadModel readModel, SemanticSpecification specification)
    {
        if (readModel.Properties.Any(property => property.Type.IsCollection || !IsScalar(property.Type)) || projection.Transitions.IsEmpty || projection.Transitions.Select(transition => transition.EventContract).Distinct().Count() != projection.Transitions.Length ||
            projection.Transitions.Any(transition => !FlatMatches(plan, specification, transition, readModel)))
        {
            return "A flat transition must use scalar event mappings, one transition per event and a key that is a required scalar event property of the identifier's value type.";
        }
        return null;
    }

    static string? ProductRejection(SemanticExecutionPlan plan, SemanticProjectionScope scope, SemanticReadModel readModel, HashSet<SemanticId> reachable)
    {
        var context = new SemanticApplicationContext(plan);
        foreach (var from in scope.From.Where(from => !SemanticProjectionProducts.IsUnreachable(from, reachable)))
        {
            foreach (var mapping in from.Mappings.Where(mapping => mapping.Factor is not null))
            {
                if (SemanticProjectionProducts.Rejection(mapping, true, plan.Events[from.EventContract], readModel.Properties, context, out _) is { } reason)
                {
                    return reason;
                }
            }
        }

        return null;
    }

    static bool HasProductOutsideFrom(SemanticProjectionScope scope) =>
        scope.Joins.Any(join => join.Mappings.Any(mapping => mapping.Factor is not null)) ||
        scope.Children.Any(child => HasProduct(child.Scope));

    static bool HasProduct(SemanticProjectionScope scope) =>
        scope.From.Any(from => from.Mappings.Any(mapping => mapping.Factor is not null)) ||
        scope.Joins.Any(join => join.Mappings.Any(mapping => mapping.Factor is not null)) ||
        scope.Children.Any(child => HasProduct(child.Scope));

    static bool ChildNullMappings(SemanticExecutionPlan plan, SemanticProjectionScope scope)
    {
        bool HasNull(SemanticId eventContract, System.Collections.Immutable.ImmutableArray<SemanticProjectionMapping> mappings) => mappings.Any(mapping => mapping.Source switch
        {
            SemanticProjectionLiteral { Value: SemanticNullValue } => true,
            SemanticProjectionEventProperty { Path: [var id] } => plan.Events[eventContract].Properties.Single(property => property.Id == id).Type.IsOptional,
            _ => false
        });
        return scope.From.Any(from => HasNull(from.EventContract, from.Mappings)) || scope.Joins.Any(join => HasNull(join.EventContract, join.Mappings)) || scope.Children.Any(child => ChildNullMappings(plan, child.Scope));
    }

    static string? ChildRejection(SemanticExecutionPlan plan, SemanticSpecification specification, SemanticProjectionChildren child, IReadOnlyList<SemanticProperty> parentProperties, SemanticTypeReference parentIdentity)
    {
        var collection = parentProperties.Single(property => property.Id == child.Property);
        var properties = plan.Model.Application.Types.Single(type => type.Id == collection.Type.Target).Properties;
        var identifier = properties.Single(property => property.Id == child.IdentifiedBy);
        var scope = child.Scope;
        var block = $"in child collection '{collection.Name}'";
        if (!ChildIdentitySupported(plan, identifier.Type)) return $"the '{identifier.Name}' element identifier {block}";
        if (!ChronicleReadModelPropertyNamesAreSafe.Check(properties, rootLevel: false) || !SemanticRunAdmission.RuntimePropertyNamesAreUnique(properties))
            return $"the element property names {block} (they conflict with one another or with Chronicle's property paths)";
        if (properties.FirstOrDefault(property => (!IsScalar(property.Type) || property.Type.IsCollection) && !scope.Children.Any(nested => nested.Property == property.Id)) is { } unsupported)
            return $"the non-scalar element property '{unsupported.Name}' {block}";
        if (!scope.Nested.IsEmpty) return $"the nested block for '{PropertyPath(plan, properties, [scope.Nested[0].Property])}' {block}";
        if (!scope.Children.IsEmpty) return $"child collection '{PropertyPath(plan, properties, [scope.Children[0].Property])}' {block}";
        if (!scope.JoinRemovals.IsEmpty) return $"the join removal for event '{plan.Events[scope.JoinRemovals[0].EventContract].Name}' {block}";
        if (scope.Every is not null) return $"the every block {block}";

        var handler = scope.From.Select(ChildFromRejection).FirstOrDefault(reason => reason is not null) ??
            scope.Removals.Select(ChildRemovalRejection).FirstOrDefault(reason => reason is not null) ??
            JoinMappingRejection(plan, scope, properties);
        return handler is null ? null : $"{handler} {block}";

        string? ChildFromRejection(SemanticProjectionFrom from)
        {
            var name = plan.Events[from.EventContract].Name;
            if (!FromKeySupported(plan, specification, from, identifier.Type)) return $"the key in the 'from {name}' block";
            if (!ParentKeyMatches(plan, specification, from.ParentKey, from.EventContract, parentIdentity)) return $"the parent key in the 'from {name}' block";

            // Typed child instances cannot tell an explicitly cleared member from a missing member.
            return FromMappingRejection(plan, properties, from, child: true);
        }

        string? ChildRemovalRejection(SemanticProjectionRemoval removal)
        {
            var name = plan.Events[removal.EventContract].Name;
            if (!RemovalKeySupported(plan, removal, identifier.Type)) return $"the removal key for event '{name}'";
            return !ParentKeyMatches(plan, specification, removal.ParentKey, removal.EventContract, parentIdentity)
                ? $"the removal's parent key for event '{name}'"
                : null;
        }
    }

    static bool ChildIdentitySupported(SemanticExecutionPlan plan, SemanticTypeReference identity) =>
        IsScalar(identity) && !identity.IsOptional && !identity.IsCollection &&
        Primitive(plan, identity) is SemanticPrimitiveType.Text or SemanticPrimitiveType.Uuid;

    static bool ParentKeyMatches(SemanticExecutionPlan plan, SemanticSpecification specification, SemanticProjectionKey? key, SemanticId eventContract, SemanticTypeReference parentIdentity) => key switch
    {
        null or SemanticProjectionValueKey { Value: SemanticProjectionEventSourceIdentity } => ScopedKeysMatch(plan, specification, eventContract, parentIdentity),
        SemanticProjectionValueKey { Value: SemanticProjectionEventProperty { Path: [var id] } } =>
            plan.Events[eventContract].Properties.Single(property => property.Id == id) is { Type: { IsOptional: false, IsCollection: false } } source &&
            IsScalar(source.Type) && SourceTypeMatches(plan, source.Type, parentIdentity) && ScopedKeysMatch(plan, specification, eventContract, parentIdentity, id),
        _ => false
    };

    // Stage lowers every event-source identity to text, so Chronicle's join would match Text "1" with Number 1,
    // while the reference keeps them distinct. Admit a join only when its event's identities have the joined key's type.
    static bool JoinIdentityMatches(SemanticExecutionPlan plan, SemanticSpecification specification, SemanticProjectionJoin join, System.Collections.Immutable.ImmutableArray<SemanticProperty> properties, SemanticId? childIdentity) =>
        ChildJoinIdentityMatches(join, childIdentity) &&
        properties.SingleOrDefault(property => property.Id == join.On) is { Type: { IsCollection: false } onType } on &&
        IsScalar(onType) &&
        Primitive(plan, onType) is SemanticPrimitiveType.Text or SemanticPrimitiveType.Uuid &&
        SemanticScopedProjectionSupport.RootJoinKeySupported(join.Key, on, plan.Events[join.EventContract], new(plan)) &&
        ScopedKeysMatch(plan, specification, join.EventContract, onType, JoinKeyProperty(join));

    static bool ChildJoinIdentityMatches(SemanticProjectionJoin join, SemanticId? identity) =>
        identity is null || (join.Key is null && join.On == identity);

    static SemanticId? JoinKeyProperty(SemanticProjectionJoin join) =>
        join.Key is SemanticProjectionValueKey { Value: SemanticProjectionEventProperty { Path: [var id] } } ? id : null;

    static bool ChildJoinIdentitiesMatch(SemanticExecutionPlan plan, SemanticSpecification specification, SemanticProjectionChildren child, System.Collections.Immutable.ImmutableArray<SemanticProperty> parentProperties)
    {
        var collection = parentProperties.SingleOrDefault(property => property.Id == child.Property);
        if (collection is null) return false;
        var properties = plan.Model.Application.Types.Single(type => type.Id == collection.Type.Target).Properties;
        return child.Scope.Joins.All(join => JoinIdentityMatches(plan, specification, join, properties, child.IdentifiedBy)) &&
            child.Scope.Children.All(nested => ChildJoinIdentitiesMatch(plan, specification, nested, properties));
    }

    static bool MappingSupported(SemanticProjectionMapping mapping)
    {
        if (mapping.Target.Length != 1) return false;
        if (mapping.Factor is not null) return mapping.Operation is SemanticProjectionOperation.Add or SemanticProjectionOperation.Subtract && mapping.Source is SemanticProjectionEventProperty { Path.Length: 1 };
        return mapping.Operation switch
        {
            SemanticProjectionOperation.Set => mapping.Source is SemanticProjectionEventProperty or SemanticProjectionEventSourceIdentity or SemanticProjectionLiteral or SemanticProjectionTemplate ||
                SemanticScopedProjectionSupport.IsOccurrence(mapping),
            SemanticProjectionOperation.SetOnce => mapping.Source is SemanticProjectionEventProperty or SemanticProjectionLiteral or SemanticProjectionTemplate ||
                SemanticScopedProjectionSupport.IsOccurrence(mapping),
            SemanticProjectionOperation.Add or SemanticProjectionOperation.Subtract => mapping.Source is SemanticProjectionEventProperty { Path.Length: 1 } or SemanticProjectionLiteral,
            SemanticProjectionOperation.Clear or SemanticProjectionOperation.Increment or SemanticProjectionOperation.Decrement => mapping.Source is null,
            _ => false
        };
    }

    static bool FromKeySupported(SemanticExecutionPlan plan, SemanticSpecification specification, SemanticProjectionFrom from, SemanticTypeReference identifier)
    {
        if (from.Key is SemanticProjectionValueKey { Value: SemanticProjectionEventSourceIdentity }) return true;
        if (from.Key is SemanticProjectionValueKey { Value: SemanticProjectionLiteral { Value: SemanticTextValue text } })
        {
            return Primitive(plan, identifier) == SemanticPrimitiveType.Text && text.Value.Length > 0 &&
                FluentTextLiteral.IsMatch(text.Value) &&
                (identifier.Kind != SemanticTypeReferenceKind.Concept ||
                    plan.Model.Application.Concepts.Single(concept => concept.Id == identifier.Target).Values is not { IsEmpty: false } values || values.Contains(text.Value));
        }
        return from.Key is SemanticProjectionValueKey { Value: SemanticProjectionEventProperty { Path: [var id] } } &&
            plan.Events[from.EventContract].Properties.SingleOrDefault(property => property.Id == id) is { Type: { IsOptional: false, IsCollection: false } } source &&
            IsScalar(source.Type) && SourceTypeMatches(plan, source.Type, identifier) &&
            ScopedKeysMatch(plan, specification, from.EventContract, identifier, id);
    }

    static bool RemovalKeySupported(SemanticExecutionPlan plan, SemanticProjectionRemoval removal, SemanticTypeReference identifier)
    {
        if (removal.Key is SemanticProjectionValueKey { Value: SemanticProjectionEventSourceIdentity }) return true;
        return removal.Key is SemanticProjectionValueKey { Value: SemanticProjectionEventProperty { Path: [var id] } } &&
            plan.Events.TryGetValue(removal.EventContract, out var @event) &&
            @event.Properties.SingleOrDefault(candidate => candidate.Id == id) is { Type: { IsOptional: false, IsCollection: false } } property &&
            IsScalar(property.Type) && SourceTypeMatches(plan, property.Type, identifier);
    }

    static bool SourceTypeMatches(SemanticExecutionPlan plan, SemanticTypeReference source, SemanticTypeReference identifier) =>
        Primitive(plan, source) == Primitive(plan, identifier) ||
        (Primitive(plan, source) == SemanticPrimitiveType.Text && Primitive(plan, identifier) == SemanticPrimitiveType.Uuid);

    static bool FlatMatches(SemanticExecutionPlan plan, SemanticSpecification specification, SemanticProjectionTransition transition, SemanticReadModel readModel)
    {
        if (!plan.Events.TryGetValue(transition.EventContract, out var @event) ||
            transition.AffectedInstance.Cardinality != AffectedInstanceCardinality.One ||
            transition.AffectedInstance.Key is not SemanticResolvedExpression { Root: SemanticExpressionRootKind.Event, Source: SemanticExpressionSourceKind.Property } key)
        {
            return false;
        }

        var identifier = readModel.Properties.Single(property => property.IsIdentifier);
        return @event.Properties.Any(property => property.Id == key.Target) &&
            FlatNamesSafe(@event, key.Target, readModel) &&
            transition.Mappings.Length == readModel.Properties.Length &&
            readModel.Properties.All(target => transition.Mappings.Count(mapping => mapping.TargetProperty == target.Id) == 1) &&
            transition.Mappings.All(mapping => FlatMappingSupported(mapping.TargetProperty, mapping.Source, @event, identifier.Id, key.Target)) &&
            @event.Properties.Single(property => property.Id == key.Target) is { Type: { IsOptional: false, IsCollection: false } } keyProperty && IsScalar(keyProperty.Type) &&
            SourceTypeMatches(plan, keyProperty.Type, identifier.Type) &&
            ScopedKeysMatch(plan, specification, transition.EventContract, identifier.Type, key.Target);
    }

    static bool FlatNamesSafe(SemanticEventContract @event, SemanticId keyProperty, SemanticReadModel readModel) =>
        ChronicleEventPropertyNameIsSafe.Check(@event.Properties.Single(property => property.Id == keyProperty).Name) &&
        @event.Properties.All(property => ChronicleEventPropertyNameIsSafe.Check(property.Name)) &&
        ChronicleReadModelPropertyNamesAreSafe.Check(readModel.Properties);

    static bool FlatMappingSupported(SemanticId targetProperty, SemanticExpression? mappingSource, SemanticEventContract @event, SemanticId identifier, SemanticId keyProperty) => mappingSource switch
    {
        SemanticResolvedExpression { Root: SemanticExpressionRootKind.Event, Source: SemanticExpressionSourceKind.Property } source =>
            @event.Properties.Any(property => property.Id == source.Target) &&
            (targetProperty != identifier || source.Target == keyProperty),
        SemanticValueExpression { Value: SemanticTextValue or SemanticNumberValue or SemanticBooleanValue } => targetProperty != identifier,
        _ => false
    };

    static SemanticPrimitiveType Primitive(SemanticExecutionPlan plan, SemanticTypeReference type) =>
        type.Kind == SemanticTypeReferenceKind.Concept
            ? plan.Model.Application.Concepts.Single(concept => concept.Id == type.Target).Primitive : type.Primitive;

    static bool ScopedKeysMatch(SemanticExecutionPlan plan, SemanticSpecification specification, SemanticId eventContract, SemanticTypeReference identifier, SemanticId? keyProperty = null)
    {
        var check = new ScopedKeyCheck(plan, specification, eventContract, identifier, keyProperty);
        return check.FactsMatch() && check.CapturesMatch() && check.CommandMatches();
    }

    static bool SameScalar(SemanticValue left, SemanticValue right) => (left, right) switch
    {
        (SemanticTextValue a, SemanticTextValue b) => a.Value == b.Value,
        (SemanticNumberValue a, SemanticNumberValue b) => a.Value == b.Value,
        (SemanticBooleanValue a, SemanticBooleanValue b) => a.Value == b.Value,
        _ => false
    };

    /// <summary>
    /// The event-source keys of one event contract, checked against the identifier a scoped projection keys on.
    /// </summary>
    /// <param name="Plan">The execution plan.</param>
    /// <param name="Specification">The specification whose facts are checked.</param>
    /// <param name="EventContract">The event contract whose keys are checked.</param>
    /// <param name="Identifier">The read-model identifier type the keys must match.</param>
    /// <param name="KeyProperty">The event property that carries the key, when it is not the event source.</param>
    sealed record ScopedKeyCheck(SemanticExecutionPlan Plan, SemanticSpecification Specification, SemanticId EventContract, SemanticTypeReference Identifier, SemanticId? KeyProperty)
    {
        public bool FactsMatch() =>
            !(Specification.GivenEvents.Any(given => given.EventContract == EventContract && !Matches(Key(given.EventSource, given.Values))) ||
                (Specification.WhenAppended is { } appended && appended.EventContract == EventContract && !Matches(Key(appended.EventSource, appended.Values))));

        // An event a capture appends takes the capture's key as its event source: the named field of the event it observes.
        public bool CapturesMatch() =>
            Plan.Captures.Values.Where(capture => capture.EventsSource is not null && capture.Appends.Any(append => append.EventContract == EventContract))
                .All(CaptureMatches);

        public bool CommandMatches()
        {
            if (Specification.When is not { } when || !Plan.Commands.TryGetValue(when.Command, out var command) ||
                !Specification.ThenErrors.IsEmpty || Specification.ThenDenied)
            {
                return true;
            }

            var inputs = when.Values.Concat(when.GeneratedValues);
            return command.Produces.Where(produced => produced.EventContract == EventContract)
                .All(produced => ProducedKeyMatches(command, produced, inputs, when.EventSource));
        }

        bool CaptureMatches(SemanticCapture capture)
        {
            var observations = Specification.GivenEvents.Select(given => (given.EventContract, given.Values))
                .Concat(Specification.WhenAppended is { } trigger ? [(trigger.EventContract, trigger.Values)] : []);
            return observations.Where(fact => capture.EventsSource!.Events.Contains(fact.EventContract))
                .All(observed => ObservedKeyMatches(capture.Key, observed.EventContract, observed.Values));
        }

        bool ObservedKeyMatches(string captureKey, SemanticId observedContract, IEnumerable<SemanticPropertyValue> observedValues)
        {
            var field = Plan.Events[observedContract].Properties.SingleOrDefault(property => string.Equals(property.Name, captureKey, StringComparison.Ordinal));
            var value = field is null ? null : observedValues.SingleOrDefault(candidate => candidate.TargetProperty == field.Id)?.Value;
            return field is not null && value is not null && Matches(new(field.Type, value));
        }

        bool ProducedKeyMatches(SemanticCommand command, SemanticProducedEvent produced, IEnumerable<SemanticPropertyValue> inputs, SemanticEventSourceIdentity? eventSource)
        {
            var destination = KeyProperty is { } key
                ? produced.Mappings.SingleOrDefault(mapping => mapping.TargetProperty == key)?.Source
                : produced.Destination ?? command.Destination?.Value;
            if (KeyProperty is not null && destination is null) return false;
            var value = destination switch
            {
                SemanticResolvedExpression { Root: SemanticExpressionRootKind.Command, Source: SemanticExpressionSourceKind.Property } property =>
                    inputs.SingleOrDefault(input => input.TargetProperty == property.Target)?.Value,
                SemanticValueExpression literal => literal.Value,
                null => eventSource?.Value,
                _ => null
            };
            var type = destination is SemanticResolvedExpression resolved
                ? command.Properties.Single(property => property.Id == resolved.Target).Type : command.Destination?.Type ?? eventSource?.Type;
            if (KeyProperty is { } propertyKey) type = Plan.Events[EventContract].Properties.Single(property => property.Id == propertyKey).Type;
            return type is not null && value is not null && Matches(new(type, value));
        }

        bool Matches(SemanticEventSourceIdentity? source) => source is not null &&
            SourceTypeMatches(Plan, source.Type, Identifier) &&
            source.Value is SemanticTextValue text &&
            UuidAllows(text.Value) && EnumerationAllows(text.Value);

        bool UuidAllows(string text) =>
            Primitive(Plan, Identifier) != SemanticPrimitiveType.Uuid ||
            (Guid.TryParseExact(text, "D", out var uuid) && uuid.ToString("D") == text);

        bool EnumerationAllows(string text) =>
            Identifier.Kind != SemanticTypeReferenceKind.Concept ||
            Plan.Model.Application.Concepts.Single(concept => concept.Id == Identifier.Target).Values is not { IsEmpty: false } values || values.Contains(text);

        SemanticEventSourceIdentity? Key(SemanticEventSourceIdentity? source, IEnumerable<SemanticPropertyValue> values) =>
            KeyProperty is { } property ? new(
                Plan.Events[EventContract].Properties.Single(candidate => candidate.Id == property).Type,
                values.SingleOrDefault(value => value.TargetProperty == property)?.Value ?? SemanticValue.Null) : source;
    }
}
