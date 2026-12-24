// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;
using SemanticPersonalData = Cratis.Stage.Semantics.SemanticPersonalData;

namespace Cratis.Stage.Host.for_SemanticPersonalData;

public class when_personal_data_is_nested : Specification
{
    SemanticExecutionPlan _plan = null!;
    SemanticPersonalData _personalData = null!;
    SemanticFact _held = null!;
    SemanticFact _stored = null!;
    SemanticFact _taken = null!;

    void Establish()
    {
        _plan = compiled_plan.From("""
            concept PersonalName : String pii
            type Person
              name PersonalName
            type Household
              members Person[]
            module Records
              feature Registration
                slice StateChange Register
                  command Register
                    recordId String identifier
                    household Household
                    label String
                    produces Registered
                      for recordId
                      household = household
                      label = label
                  event Registered
                    household Household
                    label String
                slice StateChange Rename
                  command Rename
                    recordId String identifier
                    label String
                    produces Renamed
                      for recordId
                      label = label
                  event Renamed
                    label String
            """);
        _personalData = new(_plan);
        _held = Fact("alice", "held");
        _stored = Fact(string.Empty, "stored");
    }

    void Because() => _taken = _personalData.Take(_held, _stored);

    [Fact] void should_read_only_the_event_that_can_hold_it() => string.Join(',', _personalData.Events.Select(id => _plan.Events[id].Name)).ShouldEqual("Registered");
    [Fact] void should_find_a_changed_value() => _personalData.Same(_held, _stored).ShouldBeFalse();
    [Fact] void should_take_the_stored_value() => _personalData.Same(_taken, _stored).ShouldBeTrue();
    [Fact] void should_keep_what_is_not_personal() => _taken.Values.Single(value => value.TargetProperty == Property("label")).Value.ShouldEqual(SemanticValue.Text("held"));

    SemanticId Property(string name) => _plan.Events.Values.Single(contract => contract.Name == "Registered").Properties.Single(property => property.Name == name).Id;

    SemanticFact Fact(string name, string label)
    {
        SemanticId Member(string type, string property) => _plan.Model.Application.Types.Single(candidate => candidate.Name == type).Properties.Single(candidate => candidate.Name == property).Id;
        var person = SemanticValue.Composite([new(Member("Person", "name"), SemanticValue.Text(name))]);
        var household = SemanticValue.Composite([new(Member("Household", "members"), SemanticValue.Array([person]))]);
        ImmutableArray<SemanticPropertyValue> values = [new(Property("household"), household), new(Property("label"), SemanticValue.Text(label))];
        return new(_plan.Events.Values.Single(contract => contract.Name == "Registered").Id, SemanticValue.Text("first"), values);
    }
}
