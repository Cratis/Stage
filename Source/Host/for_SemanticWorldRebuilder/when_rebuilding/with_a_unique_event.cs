// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_a_unique_event : given.a_registration_history
{
    static readonly SemanticExecutionPlan _plan = Plan("unique event Registered", "released by Withdrawn");

    [Fact] void should_accept_the_event_once_for_each_event_source() => ShouldAccept(Registered(First, "anna"), Registered(Second, "anna"));
    [Fact] void should_accept_the_event_again_after_a_release() => ShouldAccept(Registered(First, "anna"), Withdrawn(First), Registered(First, "anna"));
    [Fact] void should_refuse_the_event_again() => ShouldRefuse(Registered(First, "anna"), Registered(First, "bo"));
    [Fact] void should_refuse_the_event_again_after_a_release_of_another_event_source() => ShouldRefuse(Registered(First, "anna"), Withdrawn(Second), Registered(First, "anna"));

    static void ShouldAccept(params AppendedEventResponse[] history) => Rebuild(_plan, history).Facts.Length.ShouldEqual(history.Length);

    static void ShouldRefuse(params AppendedEventResponse[] history) =>
        Catch.Exception(() => Rebuild(_plan, history)).ShouldBeOfExactType<SemanticWorldRebuildRefused>();
}
