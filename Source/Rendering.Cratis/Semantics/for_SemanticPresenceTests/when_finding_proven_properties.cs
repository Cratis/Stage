// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests;

public class when_finding_proven_properties : Specification
{
    static readonly SemanticId _note = SemanticId.Create(SemanticKind.Property, "note");
    static readonly SemanticId _other = SemanticId.Create(SemanticKind.Property, "other");
    static readonly SemanticConditionOperand _null = new(default, SemanticValue.Null);
    static readonly SemanticComparison _supplied = Test(_note, SemanticComparisonOperator.NotEqual);
    static readonly SemanticComparison _otherSupplied = Test(_other, SemanticComparisonOperator.NotEqual);

    [Fact] void should_prove_a_supplied_property() => SemanticPresenceTests.Proven(_supplied).ShouldContainOnly(_note);
    [Fact] void should_prove_what_either_side_of_and_proves() => SemanticPresenceTests.Proven(Logical(_supplied, SemanticLogicalOperator.And, _otherSupplied)).ShouldContainOnly(_note, _other);
    [Fact] void should_prove_nothing_across_or() => SemanticPresenceTests.Proven(Logical(_supplied, SemanticLogicalOperator.Or, _supplied)).ShouldBeEmpty();
    [Fact] void should_prove_nothing_when_omitted() => SemanticPresenceTests.Proven(Test(_note, SemanticComparisonOperator.Equal)).ShouldBeEmpty();
    [Fact] void should_prove_nothing_without_a_condition() => SemanticPresenceTests.Proven(null).ShouldBeEmpty();
    [Fact] void should_prove_nothing_from_a_value_comparison() => SemanticPresenceTests.Proven(_supplied with { Right = new(default, SemanticValue.Text("x")) }).ShouldBeEmpty();
    [Fact] void should_not_be_a_test_with_an_ordering_operator() => SemanticPresenceTests.IsTest(_supplied with { Operator = SemanticComparisonOperator.GreaterThan }).ShouldBeFalse();
    [Fact] void should_not_be_a_test_with_null_on_the_left() => SemanticPresenceTests.IsTest(new(_null, SemanticComparisonOperator.NotEqual, new(_note, null))).ShouldBeFalse();
    [Fact] void should_not_be_a_test_on_a_protected_read() => SemanticPresenceTests.IsTest(_supplied with { Left = _supplied.Left with { Read = "invoice" } }).ShouldBeFalse();
    [Fact] void should_not_be_a_test_on_a_calendar_date() => SemanticPresenceTests.IsTest(_supplied with { Left = _supplied.Left with { DateOf = true } }).ShouldBeFalse();
    [Fact] void should_not_be_a_test_on_the_caller() => SemanticPresenceTests.IsTest(_supplied with { Left = _supplied.Left with { CallerId = true } }).ShouldBeFalse();

    static SemanticComparison Test(SemanticId property, SemanticComparisonOperator comparison) => new(new(property, null), comparison, _null);
    static SemanticLogicalCondition Logical(SemanticCondition left, SemanticLogicalOperator logical, SemanticCondition right) => new(left, logical, right);
}
