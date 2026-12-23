// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Screenplay.for_TimeSyntaxAdmission;

public class when_time_is_declared : Specification
{
    [Theory]
    [InlineData("concept Time : String")]
    [InlineData("type Time\n  label String")]
    [InlineData("import Scheduling.Time")]
    public void should_admit_the_named_type(string declaration)
    {
        var compilation = new ScreenplayCompiler().Compile($$"""
            {{declaration}}
            policy OpeningHours
              opensAt Time
              require authenticated
            module Booking
              feature Rooms
                slice StateChange Opening
                  event OpeningHourSet
                    opensAt Time
            """);
        compilation.Success.ShouldBeTrue();

        var failure = Catch.Exception(() => ScreenplayEventModelVisitor.EnsureBehaviorSupported(compilation.Value!));

        failure.ShouldBeNull();
    }
}
