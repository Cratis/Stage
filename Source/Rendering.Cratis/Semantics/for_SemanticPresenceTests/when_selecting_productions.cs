// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests;

public class when_selecting_productions
{
    [Theory]
    [InlineData("String", "\"call back\"")]
    [InlineData("String", "\"\"")]
    [InlineData("NoteText", "\"\"")]
    [InlineData("NoteKind", "\"urgent\"")]
    [InlineData("Int", "0")]
    [InlineData("Decimal", "0")]
    [InlineData("Bool", "false")]
    [InlineData("Date", "\"2026-01-01\"")]
    [InlineData("DateTime", "\"2026-01-01T00:00:00.0000000Z\"")]
    [InlineData("Uuid", "\"8f7a9a52-7a0e-4a52-9d3b-0c4f8a0a7c11\"")]
    [InlineData("Detail", "{}")]
    [InlineData("String[]", "[]")]
    [InlineData("String[]", "[\"a\"]")]
    public void should_treat_only_an_omitted_or_null_input_as_absent(string type, string supplied)
    {
        AssertTaken("note != null", type, supplied, true);
        AssertTaken("note != null", type, "null", false);
        AssertTaken("note != null", type, a_presence_plan.Omitted, false);
        AssertTaken("note == null", type, supplied, false);
        AssertTaken("note == null", type, "null", true);
        AssertTaken("note == null", type, a_presence_plan.Omitted, true);
    }

    [Theory]
    [InlineData("note != null and enabled == true", "\"\"", true)]
    [InlineData("note != null and enabled == true", a_presence_plan.Omitted, false)]
    [InlineData("note != null and enabled == false", "\"\"", false)]
    [InlineData("note == null or enabled == false", a_presence_plan.Omitted, true)]
    [InlineData("note == null or enabled == false", "\"\"", false)]
    [InlineData("note != null or enabled == true", "null", true)]
    public void should_combine_with_other_conditions(string condition, string note, bool recorded) =>
        AssertTaken(condition, "String", note, recorded);

    static void AssertTaken(string condition, string type, string note, bool recorded)
    {
        var narrows = condition.StartsWith("note != null", StringComparison.Ordinal) && !condition.Contains(" or ", StringComparison.Ordinal);
        var plan = a_presence_plan.Compile(condition, type, narrows ? "note = note" : string.Empty);
        var specification = a_presence_plan.With(plan, note);
        var command = plan.Commands.Values.Single();
        string[] expected = recorded ? [a_presence_plan.Requested, a_presence_plan.Recorded] : [a_presence_plan.Requested];

        a_presence_plan.Reference(plan, specification).ShouldEqual(expected);
        a_presence_plan.Names(plan, SemanticProductionSelection.Taken(plan.Model.Application, command, specification)).ShouldEqual(expected);
        a_presence_plan.Names(plan, SemanticProductionComparison.TakenAtRuntime(plan.Model.Application, command, specification)).ShouldEqual(expected);
    }
}
