// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticReactionSpecificationRenderer;

public class when_rendering_a_foreign_command_that_succeeds : given.a_refusal_outcome_with_invocation_expectations
{
    void Because()
    {
        var succeeding = Source.Replace("for \"blocked\"", "for \"done\"", StringComparison.Ordinal).Replace("id = \"blocked\"", "id = \"done\"", StringComparison.Ordinal);
        Assert.DoesNotContain("for \"blocked\"", succeeding, StringComparison.Ordinal);
        Prepare(succeeding);
        SetExpectations("done");
        ValidateExpectations();
        Validate();
        Render();
    }

    [Fact] void should_admit_the_specification() => _diagnostics.ShouldBeEmpty();
    [Fact] void should_still_settle() => _source.ShouldContain("should_settle() => _settled.ShouldBeTrue()");
    [Fact] void should_leave_the_other_slices_events_out_of_the_facts() => _source.ShouldContain("_facts = [.. persisted.Skip(initial).Where(fact => fact.Content is not (");
    [Fact] void should_append_nothing_of_its_own() => _source.ShouldContain("_facts.Length.ShouldEqual(0)");
    [Fact] void should_compare_the_recorded_command_value() => _source.ShouldContain("should_match_authored_invocation_1_id()");
}
#endif
