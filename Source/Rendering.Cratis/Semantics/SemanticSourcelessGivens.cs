// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

internal static class SemanticSourcelessGivens
{
    internal const string Code = "STAGE-ESM-051";
    internal const string Reason = "A sourceless given feeds a projection that needs its event source identity; the reference result is Unsupported (Screenplay decision 0101). State `for` on the given.";

    /// <summary>
    /// The identity of the event source a sourceless fact is placed on when the specification has no action source.
    /// </summary>
    internal const string NoActionSourceValue = "when-append";

    /// <summary>
    /// Gets whether a projection needs the identity of a sourceless given, which the reference reports as Unsupported.
    /// A transition projection reads event values only, so it never needs the identity.
    /// </summary>
    /// <param name="application">The application.</param>
    /// <param name="fact">The given fact.</param>
    /// <returns>True when the fact has no event source and a scoped projection observes it by identity.</returns>
    internal static bool NeedsProjectedIdentity(SemanticApplication application, SemanticSpecificationEvent fact) =>
        fact.EventSource is null && SemanticVersionFeatures.Slices(application)
            .SelectMany(slice => slice.Projections)
            .Any(projection => projection.Scope is { } scope && ObservesSource(scope, fact.EventContract, false));

    /// <summary>
    /// Gets the fixed identity for sourceless facts when nothing acts on an event source, different from every identity the specification states.
    /// </summary>
    /// <param name="specification">The specification.</param>
    /// <returns>The first of <see cref="NoActionSourceValue"/>, then that value with a numeric suffix, that the specification does not state.</returns>
    internal static string NoActionSource(SemanticSpecification specification) =>
        NoActionSource(new[] { specification.When?.EventSource, specification.WhenAppended?.EventSource }
            .Concat(specification.GivenEvents.Select(fact => fact.EventSource))
            .Concat(specification.ThenEvents.Select(fact => fact.EventSource)));

    /// <summary>
    /// Gets the fixed identity for sourceless facts, different from every stated identity.
    /// </summary>
    /// <param name="statedSources">The event sources the specification states.</param>
    /// <returns>The first of <see cref="NoActionSourceValue"/>, then that value with a numeric suffix, that is not stated.</returns>
    internal static string NoActionSource(IEnumerable<SemanticEventSourceIdentity?> statedSources)
    {
        var stated = statedSources
            .Select(source => source?.Value)
            .OfType<SemanticTextValue>()
            .Select(text => text.Value)
            .ToHashSet(StringComparer.Ordinal);
        var candidate = NoActionSourceValue;
        for (var suffix = 1; stated.Contains(candidate); suffix++)
        {
            candidate = $"{NoActionSourceValue}:{suffix}";
        }

        return candidate;
    }

    /// <summary>
    /// Gets the event source the specification's action appends to, which a sourceless given shares (Screenplay decision 0101).
    /// </summary>
    /// <param name="specification">The specification.</param>
    /// <param name="command">The command the specification executes, when it has one.</param>
    /// <param name="taken">Gets the productions selected by the action when their conditions do not depend on views.</param>
    /// <returns>The source, where none means no action source, and whether the choice is ambiguous.</returns>
    /// <remarks>
    /// A condition that reads a view cannot be decided before the givens are placed, because the givens feed that view.
    /// Every production then counts, and the choice is ambiguous when they would append to different sources.
    /// When the action appends to more than one source the first actual production is the deterministic choice.
    /// </remarks>
    internal static (SemanticEventSourceIdentity? Source, bool Ambiguous) ActionSource(SemanticSpecification specification, SemanticCommand? command, Func<IEnumerable<SemanticProducedEvent>> taken)
    {
        if (specification.WhenAppended is { } appended) return (appended.EventSource, false);
        if (specification.When is not { } when || command is null) return (null, false);

        var undecided = command.Produces.Any(ReadsView);
        var sources = DestinationSources(when, command, undecided ? command.Produces : taken());
        if (sources is null) return (null, true);
        if (undecided && sources.Select(source => source?.Value).Distinct().Skip(1).Any()) return (null, true);

        return (sources.Count == 0 ? when.EventSource : sources[0], false);
    }

    // Keep one source per production, in production order. A null list means a destination could not be resolved.
    internal static IReadOnlyList<SemanticEventSourceIdentity?>? DestinationSources(
        SemanticSpecificationCommand when, SemanticCommand command, IEnumerable<SemanticProducedEvent> productions)
    {
        var inputs = when.Values.Concat(when.GeneratedValues).ToDictionary(value => value.TargetProperty, value => value.Value);
        var sources = new List<SemanticEventSourceIdentity?>();
        foreach (var produced in productions)
        {
            var destination = SemanticDestinations.Of(command, produced);
            if (destination is null)
            {
                sources.Add(when.EventSource);
            }
            else if (destination is SemanticResolvedExpression { Root: SemanticExpressionRootKind.Command, Source: SemanticExpressionSourceKind.Property } reference &&
                inputs.TryGetValue(reference.Target, out var value))
            {
                sources.Add(new(command.Properties.Single(property => property.Id == reference.Target).Type, value));
            }
            else
            {
                return null;
            }
        }

        return sources;
    }

    /// <summary>
    /// Gets whether a condition reads a view, so it cannot be decided until the facts that feed the view exist.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <returns>True when the condition reads a view.</returns>
    internal static bool ConditionReadsView(SemanticCondition condition) => condition switch
    {
        SemanticLogicalCondition logical => ConditionReadsView(logical.Left) || ConditionReadsView(logical.Right),
        SemanticComparison comparison => SemanticConditionArithmetic.Operands(comparison).Any(operand => operand.Read is not null),
        _ => false
    };

    static bool ReadsView(SemanticProducedEvent produced) => produced.When is { } condition && ConditionReadsView(condition);

    static bool ObservesSource(SemanticProjectionScope scope, SemanticId contract, bool child) =>
        EveryObservesSource(scope, contract) ||
        scope.From.Any(contribution => ObservesSource(contribution, contract, child)) ||
        scope.Removals.Any(removal => ObservesSource(removal, contract, child)) ||
        scope.Joins.Any(join => join.EventContract == contract) ||
        scope.JoinRemovals.Any(removal => removal.EventContract == contract && ObservesSource(removal.Key)) ||
        scope.Children.Any(nested => ObservesSource(nested.Scope, contract, true)) ||
        scope.Nested.Any(nested => ObservesSource(nested.Scope, contract, child));

    static bool EveryObservesSource(SemanticProjectionScope scope, SemanticId contract) =>
        scope.Every is { SubscribesToAllEvents: true } ||
        (scope.Every is { } every && Projections.ProjectionReferencedEventNamesAreUnique.ScopeEvents(scope).Contains(contract) &&
            every.Mappings.Any(ReadsSource));

    static bool ObservesSource(SemanticProjectionFrom contribution, SemanticId contract, bool child) =>
        contribution.EventContract == contract &&
        (ObservesSource(contribution.Key) || ObservesParent(contribution.ParentKey, child) || contribution.Mappings.Any(ReadsSource));

    static bool ObservesSource(SemanticProjectionRemoval removal, SemanticId contract, bool child) =>
        removal.EventContract == contract && (ObservesSource(removal.Key) || ObservesParent(removal.ParentKey, child));

    static bool ObservesParent(SemanticProjectionKey? key, bool child) => key is null ? child : ObservesSource(key);

    static bool ObservesSource(SemanticProjectionKey key) => key switch
    {
        SemanticProjectionValueKey value => !Independent(value.Value),
        SemanticProjectionPartsKey parts => parts.Parts.Any(part => !Independent(part.Value)),
        SemanticProjectionCompositeKey composite => composite.Parts.Any(part => !Independent(part.Value)),
        _ => true
    };

    static bool ReadsSource(SemanticProjectionMapping mapping) =>
        (mapping.Source is { } source && !Independent(source)) || (mapping.Factor is { } factor && !Independent(factor));

    static bool Independent(SemanticProjectionValue value) => value switch
    {
        SemanticProjectionEventProperty or SemanticProjectionLiteral => true,
        SemanticProjectionTemplate template => template.Parts.All(part => part.Value is null || Independent(part.Value)),
        _ => false
    };
}
