// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// The single-hop reaction selected by a concrete append fixture.
/// </summary>
/// <param name="Reaction">The reactor whose handler receives the fixture.</param>
/// <param name="Trigger">The selected event trigger.</param>
/// <param name="Fires">Whether the fixture satisfies the modeled condition.</param>
internal sealed record SemanticReactionSpecification(SemanticReaction Reaction, SemanticReactionTrigger Trigger, bool Fires)
{
    internal static SemanticSpecificationAppend Input(SemanticSpecification specification)
    {
        if (specification.WhenRedelivered is not { } redelivery) return specification.WhenAppended!;
        var given = specification.GivenEvents[redelivery.Given];

        return new(given.EventContract, given.Values) { EventSource = given.EventSource, Route = given.Route };
    }

    // A specification runs only its own slice's reactions (Screenplay decision 0115). A redelivery names its reaction explicitly,
    // and is delivered to that reaction wherever it is declared, as the reference executor does.
    internal static IEnumerable<SemanticReactionSpecification> Candidates(SemanticApplicationContext context, SemanticSpecification specification, SemanticSpecificationAppend append) =>
        (specification.WhenRedelivered is { } redelivery
            ? SemanticVersionFeatures.Slices(context.Application).SelectMany(slice => slice.Reactions.IsDefault ? [] : slice.Reactions).Where(reaction => reaction.Id == redelivery.Reaction)
            : SemanticSpecificationAdmission.RunningReactions(context, specification))
            .SelectMany(reaction => reaction.Triggers.Where(trigger => trigger.Kind == SemanticReactionTriggerKind.Event && trigger.Source == append.EventContract)
                .Select(trigger => new SemanticReactionSpecification(reaction, trigger, SemanticObserverFilterMatching.Matches(reaction.From, append.Route, context) && (trigger.Where is null || Matches(trigger.Where, append)))));

    internal SemanticSpecification Lower(SemanticSpecification specification, SemanticApplicationContext context)
    {
        var invocations = Trigger.Invokes.Where(invocation => invocation.Ability is null);
        var invocation = invocations.Single();
        var command = context.Commands[invocation.Command];
        var values = command.Properties.Where(property => !property.IsGenerated).Select(property => new SemanticPropertyValue(
            property.Id,
            invocation.Mappings.SingleOrDefault(mapping => mapping.TargetProperty == property.Id) is { } mapping
                ? Evaluate(mapping.Source, Input(specification)) : SemanticValue.Null));

        // The single invocation takes the first value pinned for each of its generated properties (ESM v30, 'given generated').
        // A second pin is for a second invocation, which this single-hop scenario never makes.
        var generated = specification.GivenGenerated.IsDefault ? []
            : specification.GivenGenerated.Where(pinned => pinned.Command == command.Id).GroupBy(pinned => pinned.Property).Select(group => new SemanticPropertyValue(group.Key, group.First().Value)).ToArray();

        // A reaction never forwards the fixture caller. The generated scenario establishes identity
        // from the reactor attribute, not from this lowered command fixture.
        return specification with { When = new(command.Id, [.. values]) { GeneratedValues = [.. generated] }, WhenAppended = null, WhenRedelivered = null, GivenCaller = null };
    }

    internal IEnumerable<SemanticProducedEvent> InvokedProductions(SemanticSpecification specification, SemanticApplicationContext context)
    {
        var invocations = Trigger.Invokes.Where(invocation => invocation.Ability is null).ToArray();
        if (invocations.Length == 0) return [];
        var command = context.Commands[invocations.Single().Command];
        var conditionProperties = command.Produces.Where(produced => produced.When is not null)
            .SelectMany(produced => SemanticProductionSelection.Properties(produced.When!)).ToHashSet();

        // Generated invocation operands have no pins; the lowered specification's generation gate refuses them.
        if (command.Properties.Any(property => property.IsGenerated && conditionProperties.Contains(property.Id))) return command.Produces;
        return SemanticProductionSelection.Taken(context.Application, command, Lower(specification, context));
    }

    internal static SemanticValue Evaluate(SemanticExpression expression, SemanticSpecificationAppend append) => expression switch
    {
        SemanticValueExpression literal => literal.Value,
        SemanticResolvedExpression { Root: SemanticExpressionRootKind.Event, Source: SemanticExpressionSourceKind.Property } property =>
            append.Values.Single(value => value.TargetProperty == property.Target).Value,
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticExpression), expression.Kind)
    };

    static bool Matches(SemanticCondition condition, SemanticSpecificationAppend append) => condition switch
    {
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.And } logical => Matches(logical.Left, append) && Matches(logical.Right, append),
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.Or } logical => Matches(logical.Left, append) || Matches(logical.Right, append),
        SemanticComparison comparison => Compare(comparison, append),
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticCondition), condition.GetType().Name)
    };

    static bool Compare(SemanticComparison comparison, SemanticSpecificationAppend append)
    {
        var left = Operand(comparison.Left, append);
        var right = Operand(comparison.Right, append);

        return comparison.Operator switch
        {
            SemanticComparisonOperator.Equal => Equal(left, right),
            SemanticComparisonOperator.NotEqual => !Equal(left, right),
            _ => CompareNumbers(comparison.Operator, (SemanticNumberValue)left, (SemanticNumberValue)right)
        };
    }

    static bool CompareNumbers(SemanticComparisonOperator operation, SemanticNumberValue left, SemanticNumberValue right) => operation switch
    {
        SemanticComparisonOperator.GreaterThan => left.Value > right.Value,
        SemanticComparisonOperator.GreaterThanOrEqual => left.Value >= right.Value,
        SemanticComparisonOperator.LessThan => left.Value < right.Value,
        SemanticComparisonOperator.LessThanOrEqual => left.Value <= right.Value,
        _ => throw UnsupportedSemanticRendering.For(nameof(SemanticComparisonOperator), operation)
    };

    static bool Equal(SemanticValue left, SemanticValue right) => (left, right) switch
    {
        (SemanticArrayValue a, SemanticArrayValue b) => a.Values.Length == b.Values.Length && a.Values.Zip(b.Values).All(pair => Equal(pair.First, pair.Second)),
        (SemanticCompositeValue a, SemanticCompositeValue b) => a.Properties.Length == b.Properties.Length && a.Properties.All(property => b.Properties.Any(other => other.TargetProperty == property.TargetProperty && Equal(property.Value, other.Value))),
        _ => Equals(left, right)
    };

    static SemanticValue Operand(SemanticConditionOperand operand, SemanticSpecificationAppend append) => operand.Property.IsSet
        ? append.Values.Single(value => value.TargetProperty == operand.Property).Value : operand.Value!;
}
