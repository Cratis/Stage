// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Screenplay.for_TimeSyntaxAdmission;

public class when_refusing_the_time_primitive : Specification
{
    const string Event = """
        module Booking
          feature Rooms
            slice StateChange Opening
              event OpeningHourSet
        """;

    [Theory]
    [InlineData(Event + "\n        opensAt Time")]
    [InlineData(Event + "\n        opensAt Time optional")]
    [InlineData(Event + "\n        opensAt Time[]")]
    [InlineData("concept OpeningHour : Time\n" + Event)]
    [InlineData("policy OpeningHours\n  opensAt Time\n  require authenticated\n" + Event)]
    public void should_refuse_the_model_before_legacy_translation(string source)
    {
        var compilation = new ScreenplayCompiler().Compile(source);
        compilation.Success.ShouldBeTrue();

        var failure = Catch.Exception(() => ScreenplayEventModelVisitor.EnsureBehaviorSupported(compilation.Value!));

        failure.ShouldBeOfExactType<InvalidEventModel>();
        failure!.Message.ShouldContain("STAGE-ESM-016:");
    }
}
