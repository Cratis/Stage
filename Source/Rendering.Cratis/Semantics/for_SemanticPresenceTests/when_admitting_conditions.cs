// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticPresenceTests;

public class when_admitting_conditions : Specification
{
    SemanticApplicationContext _context = null!;
    LocatedSemanticSlice _located = null!;
    SemanticCommand _command = null!;
    SemanticProducedEvent _recorded = null!;
    SemanticComparison _supplied = null!;
    SemanticComparison _omitted = null!;

    void Establish()
    {
        // The twin has an admitted ESM version, so the refusals below come from the conditions and not from v88.
        var source = a_rendered_presence_command.Source("String");
        _context = a_rendered_presence_command.Locate(a_rendered_presence_command.RequiredTwin(source)).Context;
        _located = a_rendered_presence_command.Locate(source).Slice;
        _command = _located.Slice.Commands.Single();
        _recorded = _command.Produces[1];
        _supplied = (SemanticComparison)((SemanticLogicalCondition)_recorded.When!).Left;
        _omitted = (SemanticComparison)_command.Produces[2].When!;
    }

    [Fact] void should_admit_a_narrowed_production() => Errors(_command).ShouldBeEmpty();
    [Fact] void should_refuse_a_required_value_behind_an_omission_test() => Refused(_omitted).ShouldBeTrue();
    [Fact] void should_refuse_a_required_value_behind_or() => Refused(new SemanticLogicalCondition(_supplied, SemanticLogicalOperator.Or, _supplied)).ShouldBeTrue();
    [Fact] void should_refuse_a_required_value_without_a_condition() => Refused(null).ShouldBeTrue();
    [Fact] void should_refuse_a_test_on_a_required_input() => Refused(_supplied with { Left = new(_command.Properties[0].Id, null) }).ShouldBeTrue();
    [Fact] void should_refuse_a_required_value_that_only_another_production_proves() => Refused([_recorded, _recorded with { When = null }]).ShouldBeTrue();
    [Fact] void should_refuse_an_optional_event_source_even_when_supplied() =>
        Refused([_recorded with { Destination = _recorded.Mappings.Single().Source }]).ShouldBeTrue();
    [Fact] void should_refuse_a_handler_with_a_conditional_output() =>
        Errors(_command with { Handler = new("handler", 1) }).Select(diagnostic => diagnostic.Code).ShouldContain("STAGE-ESM-019");
    [Fact] void should_refuse_null_outside_a_production() => SemanticConditionRendering.CanRender(_supplied, _command.Properties, _context).ShouldBeFalse();
    [Fact] void should_not_render_null_outside_a_production() =>
        Assert.Throws<UnsupportedSemanticRendering>(() => SemanticConditionRendering.Render(_supplied, new(_command.Properties, "command", _context)));

    bool Refused(SemanticCondition? condition) => Refused([_command.Produces[0], _recorded with { When = condition }]);

    bool Refused(ImmutableArray<SemanticProducedEvent> productions) => Errors(_command with { Produces = productions })
        .Any(diagnostic => diagnostic.Code == "STAGE-ESM-006");

    ArtifactRenderDiagnostic[] Errors(SemanticCommand command) =>
        [.. SemanticCratisAdmission.Evaluate(_context, [_located with { Slice = _located.Slice with { Commands = [command] } }]).Where(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error)];
}
