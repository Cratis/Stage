// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticRunAdmission.when_checking_command_specifications;

public class with_an_unpinned_generated_value_in_a_clock_condition : given.a_run_specification
{
    void Establish() => Prepare("""
        time zone "Europe/Berlin"
        concept OtherId : Uuid
        module Scheduling
          feature Windows
            slice StateChange Keep
              command Keep
                id String identifier
                at Date
                other OtherId generated
                produces when at == today and other == other
                  Kept
                    for id
                    at = at
              event Kept
                at Date
              specification Branch
                given clock "2026-03-29T12:00:00Z"
                when Keep
                  id = "window"
                  at = "2026-03-29"
                then Kept
                  at = "2026-03-29"
        """);

    void Because() => Check();

    [Fact] void should_defer_the_missing_fixture_to_execution() => Refusal().ShouldEqual("<admitted>");
}
