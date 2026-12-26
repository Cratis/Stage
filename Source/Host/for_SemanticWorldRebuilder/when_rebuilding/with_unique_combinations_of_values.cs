// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics.Execution;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_unique_combinations_of_values : given.a_registration_history
{
    static readonly SemanticExecutionPlan _plan = Plan("unique name, number on Registered");

    [Fact] void should_accept_a_combination_that_shares_only_the_name() => ShouldAccept(_plan, Registered(First, "anna", 1), Registered(Second, "anna", 2));
    [Fact] void should_accept_a_combination_that_shares_only_the_number() => ShouldAccept(_plan, Registered(First, "anna", 1), Registered(Second, "bo", 1));
    [Fact] void should_refuse_a_combination_that_is_taken() => ShouldRefuse(_plan, Registered(First, "anna", 1), Registered(Second, "anna", 1));
}
