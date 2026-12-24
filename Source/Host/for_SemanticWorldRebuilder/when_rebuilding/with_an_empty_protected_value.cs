// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_an_empty_protected_value : a_stored_typed_event
{
    [Theory]
    [InlineData("String", "")]
    [InlineData("Uuid", "00000000-0000-0000-0000-000000000000")]
    [InlineData("Date", "0001-01-01")]
    [InlineData("DateTime", "0001-01-01T00:00:00.0000000+00:00")]
    public void should_give_a_required_personal_value_the_lowest_value_of_its_type(string primitive, string expected)
    {
        Prepare("Protected", ValidValue(primitive), exactSchema: true, concepts: $"concept Protected : {primitive} pii");

        Rebuilt().ShouldEqual(SemanticValue.Text(expected));
    }

    [Theory]
    [InlineData("Uuid")]
    [InlineData("Date")]
    [InlineData("DateTime")]
    public void should_leave_an_optional_personal_value_absent(string primitive)
    {
        Prepare("Protected?", ValidValue(primitive), exactSchema: true, concepts: $"concept Protected : {primitive} pii");

        Rebuilt().ShouldEqual(SemanticValue.Null);
    }

    [Theory]
    [InlineData("Uuid", " secret")]
    [InlineData("Date", " secret")]
    [InlineData("DateTime", " secret")]
    [InlineData("Uuid", "")]
    [InlineData("Date", "")]
    [InlineData("DateTime", "")]
    public void should_refuse_a_value_that_is_not_personal(string primitive, string protection)
    {
        Prepare("Protected", ValidValue(primitive), exactSchema: true, concepts: $"concept Protected : {primitive}{protection}");

        Catch.Exception(() => Rebuilt()).ShouldBeOfExactType<SemanticWorldRebuildRefused>();
    }

    static string ValidValue(string primitive) => primitive switch
    {
        "Uuid" => "\"0b0e7a52-5717-4562-b3fc-2c963f66afa6\"",
        "Date" => "\"2026-09-24\"",
        "DateTime" => "\"2026-09-24T12:00:00.1234567+05:30\"",
        _ => "\"text\""
    };

    SemanticValue Rebuilt()
    {
        // Set directly, because the converter used to prepare the event does not keep empty text for a typed property.
        _stored.Content = """{"projectId":"3fa85f64-5717-4562-b3fc-2c963f66afa6","value":""}""";
        var property = _typedPlan.Events.Values.Single().Properties.Single(property => property.Name == "value").Id;
        return SemanticWorldRebuilder.Create(_typedPlan, [_stored], 0, evidence: Evidence).Facts.Single().Values.Single(value => value.TargetProperty == property).Value;
    }
}
