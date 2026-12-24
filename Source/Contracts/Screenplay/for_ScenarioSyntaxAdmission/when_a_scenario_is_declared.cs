// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Screenplay.for_ScenarioSyntaxAdmission;

public class when_a_scenario_is_declared : Specification
{
    Exception? _failure;

    void Because()
    {
        var compilation = new ScreenplayCompiler().Compile("""
            module Orders
              feature Fulfillment
                scenario Deliver
                  step Place
                    when PlaceOrder
                slice StateChange Placing
                  command PlaceOrder
                    number String
            """);
        compilation.Success.ShouldBeTrue();
        _failure = Catch.Exception(() => ScreenplayEventModelVisitor.EnsureBehaviorSupported(compilation.Value!));
    }

    [Fact] void should_refuse_the_model() => _failure.ShouldBeOfExactType<InvalidEventModel>();
    [Fact] void should_name_the_code_and_the_scenario() => _failure.Message.ShouldContain("STAGE-ESM-016: Stage does not support scenarios; scenario 'Deliver'");
}
