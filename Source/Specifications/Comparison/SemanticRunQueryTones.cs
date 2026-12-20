// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Specifications.Commands;

namespace Cratis.Stage.Specifications.Comparison;

/// <summary>
/// Decorates query rows with the words and tone a query declares, mirroring Screenplay's query tone evaluation:
/// the first case whose condition holds wins, then the otherwise outcome, else both values are null.
/// </summary>
internal static class SemanticRunQueryTones
{
    internal static string? CalendarFailure(SemanticApplication application, SemanticKeyedQuery query, SemanticSpecification specification) =>
        query.Calendar is null || !SemanticQueryCalendarSupport.UsesClock(query)
            ? null
            : SemanticQueryCalendarSupport.ScenarioZone(application, query, specification.GivenTimeZone).Failure;

    internal static SemanticRunProjections.Projected[] Apply(
        SemanticExecutionPlan plan,
        SemanticKeyedQuery query,
        SemanticSpecification? specification,
        SemanticRunProjections.Projected[] rows)
    {
        var clock = SemanticQueryCalendarSupport.UsesClock(query) ? ClockOf(plan.Model.Application, query, specification) : null;
        return Decorate(plan, query, clock, Retain(plan, query, clock, rows));
    }

    static SemanticRunProjections.Projected[] Decorate(
        SemanticExecutionPlan plan,
        SemanticKeyedQuery query,
        SemanticCommandClock? clock,
        SemanticRunProjections.Projected[] rows)
    {
        if (query.Tones is not { } tone) return rows;

        var dates = DateMembers(plan, query.ReadModel);
        var words = SemanticQueryTone.ResultFieldId(query.Id, tone.Field);
        var severity = SemanticQueryTone.ResultFieldId(query.Id, tone.ToneField);

        return [.. rows.Select(row =>
        {
            var values = row.Values.ToDictionary(value => value.TargetProperty, value => value.Value);
            var outcome = tone.Cases.FirstOrDefault(@case => Matches(@case.Condition, values, dates, clock))?.Outcome ?? tone.Otherwise;
            return row with
            {
                Values = row.Values
                    .Add(new(words, outcome is null ? SemanticValue.Null : SemanticValue.Text(outcome.Label)))
                    .Add(new(severity, outcome is null ? SemanticValue.Null : SemanticValue.Text(outcome.Tone)))
            };
        })];
    }

    static SemanticRunProjections.Projected[] Retain(
        SemanticExecutionPlan plan,
        SemanticKeyedQuery query,
        SemanticCommandClock? clock,
        SemanticRunProjections.Projected[] rows)
    {
        if (query.Where is not { } where) return rows;

        var dates = DateMembers(plan, query.ReadModel);
        return [.. rows.Where(row => Matches(where, row.Values.ToDictionary(value => value.TargetProperty, value => value.Value), dates, clock))];
    }

    static SemanticCommandClock ClockOf(SemanticApplication application, SemanticKeyedQuery query, SemanticSpecification? specification)
    {
        if (specification is null || (!SemanticSpecificationClock.TryGetQueryClock(specification, out var instant) &&
            (query.Calendar is null || !SemanticSpecificationClock.TryGetOccurrence(specification, out instant))))
        {
            throw new InvalidSemanticContract("A query with a clock-based tone needs the execution instant.");
        }

        var (zone, failure) = SemanticQueryCalendarSupport.ScenarioZone(application, query, specification.GivenTimeZone);
        return failure is null ? new(instant, zone!) : throw new InvalidSemanticContract(failure);
    }

    static Dictionary<SemanticId, SemanticPrimitiveType> DateMembers(SemanticExecutionPlan plan, SemanticId model) =>
        plan.ReadModels[model].Properties
            .Select(property => (property.Id, Primitive: property.Type.Kind switch
            {
                SemanticTypeReferenceKind.Primitive => property.Type.Primitive,
                SemanticTypeReferenceKind.Concept => plan.Model.Application.Concepts.FirstOrDefault(concept => concept.Id == property.Type.Target)?.Primitive ?? SemanticPrimitiveType.Unknown,
                _ => SemanticPrimitiveType.Unknown
            }))
            .Where(pair => pair.Primitive is SemanticPrimitiveType.Date or SemanticPrimitiveType.DateTime)
            .ToDictionary(pair => pair.Id, pair => pair.Primitive);

    static bool Matches(SemanticCondition condition, Dictionary<SemanticId, SemanticValue> values, Dictionary<SemanticId, SemanticPrimitiveType> dates, SemanticCommandClock? clock) => condition switch
    {
        SemanticLogicalCondition { Operator: SemanticLogicalOperator.And } logical => Matches(logical.Left, values, dates, clock) && Matches(logical.Right, values, dates, clock),
        SemanticLogicalCondition logical => Matches(logical.Left, values, dates, clock) || Matches(logical.Right, values, dates, clock),
        SemanticComparison comparison => Compare(comparison, values, dates, clock),
        _ => throw new InvalidSemanticContract("Unknown query tone condition.")
    };

    static bool Compare(SemanticComparison comparison, Dictionary<SemanticId, SemanticValue> values, Dictionary<SemanticId, SemanticPrimitiveType> dates, SemanticCommandClock? clock)
    {
        var left = values.GetValueOrDefault(comparison.Left.Property, SemanticValue.Null);
        if (comparison.Right.Value is SemanticNullValue) return left is SemanticNullValue && comparison.Operator == SemanticComparisonOperator.Equal;
        if (left is SemanticNullValue) return false;
        return comparison.Right.Clock is not null && clock is not null
            ? clock.Compare(comparison, values)
            : SemanticConditionEvaluator.Evaluate(comparison, values, dates);
    }
}
