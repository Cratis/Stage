// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Specifications.Commands.for_SemanticRuleEvaluation;

public class when_testing_presence
{
    static readonly SemanticId _note = SemanticId.Create(SemanticKind.Property, "note");

    [Fact] public void should_hold_for_text() => AssertPresent(new() { [_note] = SemanticValue.Text("2026-01-01") }, true);
    [Fact] public void should_hold_for_empty_text() => AssertPresent(new() { [_note] = SemanticValue.Text(string.Empty) }, true);
    [Fact] public void should_hold_for_zero() => AssertPresent(new() { [_note] = SemanticValue.Number(0) }, true);
    [Fact] public void should_hold_for_false() => AssertPresent(new() { [_note] = SemanticValue.Boolean(false) }, true);
    [Fact] public void should_hold_for_an_empty_collection() => AssertPresent(new() { [_note] = SemanticValue.Array([]) }, true);
    [Fact] public void should_not_hold_for_an_explicit_null() => AssertPresent(new() { [_note] = SemanticValue.Null }, false);
    [Fact] public void should_not_hold_for_an_omitted_value() => AssertPresent([], false);

    static void AssertPresent(Dictionary<SemanticId, SemanticValue> values, bool present)
    {
        // A date property is otherwise compared as a date, which has no answer for an absent value.
        foreach (var dates in new Dictionary<SemanticId, SemanticPrimitiveType>?[] { null, new() { [_note] = SemanticPrimitiveType.Date } })
        {
            SemanticRuleEvaluation.Condition(Test(SemanticComparisonOperator.NotEqual), values, dateTypes: dates).ShouldEqual(present);
            SemanticRuleEvaluation.Condition(Test(SemanticComparisonOperator.Equal), values, dateTypes: dates).ShouldEqual(!present);
        }
    }

    static SemanticComparison Test(SemanticComparisonOperator comparison) => new(new(_note, null), comparison, new(default, SemanticValue.Null));
}
