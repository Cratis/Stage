// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticSeeds;

public class when_a_seed_names_a_foreign_event : Specification
{
    bool _success = true;
    string[] _codes = [];

    void Because()
    {
        var result = new ScreenplayCompiler().Compile("""
        module Shipping
          feature Tracking
            slice Translate Receive
              direction inbound
              event Arrived from "carrier"
                id String
              event Recorded
                id String
              capture Feed
                source events
                  from Arrived
                key id
                append Recorded
                  id = $.id
        seed
          for "parcel"
            Arrived
              id = "parcel"
        """);
        _success = result.Success;
        _codes = [.. result.Diagnostics.Select(diagnostic => diagnostic.Code)];
    }

    [Fact] void should_refuse_the_source_at_compile_time() => _success.ShouldBeFalse();
    [Fact] void should_name_the_foreign_event_rule() => _codes.ShouldContain("PLAY0613");
}
