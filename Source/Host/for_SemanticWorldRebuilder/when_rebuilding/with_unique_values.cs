// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_unique_values : given.a_registration_history
{
    static readonly SemanticExecutionPlan _plan = Plan("unique name on Registered", "unique label on Imported", "released by Withdrawn");

    [Fact] void should_accept_a_value_after_its_owner_released_it() => ShouldAccept(Registered(First, "anna"), Withdrawn(First), Registered(Second, "anna"));
    [Fact] void should_accept_a_value_after_its_owner_replaced_it() => ShouldAccept(Registered(First, "anna"), Registered(First, "bo"), Registered(Second, "anna"));
    [Fact] void should_accept_a_value_its_owner_has_already() => ShouldAccept(Registered(First, "anna"), Imported(First, "anna"));
    [Fact] void should_accept_another_casing() => ShouldAccept(Registered(First, "anna"), Registered(Second, "ANNA"));
    [Fact] void should_refuse_a_value_that_another_event_claims() => ShouldRefuse(Registered(First, "anna"), Imported(Second, "anna"));
    [Fact] void should_refuse_a_value_that_someone_else_released() => ShouldRefuse(Registered(First, "anna"), Withdrawn(Second), Registered(Second, "anna"));
    [Fact] void should_refuse_a_value_that_was_claimed_again_after_a_release() => ShouldRefuse(Registered(First, "anna"), Withdrawn(First), Registered(First, "anna"), Registered(Second, "anna"));

    static void ShouldAccept(params AppendedEventResponse[] history) => Rebuild(_plan, history).Facts.Length.ShouldEqual(history.Length);

    static void ShouldRefuse(params AppendedEventResponse[] history) =>
        Catch.Exception(() => Rebuild(_plan, history)).ShouldBeOfExactType<SemanticWorldRebuildRefused>();
}
