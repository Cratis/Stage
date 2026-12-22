// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Syntax.Projections;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Screenplay;
using Xunit;

namespace Cratis.Stage.Contracts.for_ProjectionConverter;

public class when_converting_an_all_block_with_unmatched_joins : Specification
{
    Exception? _error;

    void Because() => _error = Catch.Exception(() => ProjectionConverter.Convert(new ProjectionSyntax(
        "Activity",
        "Activity",
        null,
        AutoMapMode.Inherit,
        null,
        [new AllSyntax([], AutoMapMode.Inherit, SourceLocation.Start) { IncludeUnmatchedJoins = true }],
        SourceLocation.Start)));

    [Fact] void should_refuse_to_drop_the_unmatched_joins() => _error.ShouldBeOfExactType<UnsupportedProjectionConversion>();
}
