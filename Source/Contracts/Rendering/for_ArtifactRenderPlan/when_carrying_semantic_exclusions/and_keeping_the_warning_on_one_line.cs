// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Rendering.for_ArtifactRenderPlan.when_carrying_semantic_exclusions;

public class and_keeping_the_warning_on_one_line : given.a_request_with_exclusions
{
    void Establish() => _request = _request with
    {
        Exclusions = [_slice with { Diagnostics = [_slice.Diagnostics[0] with { Message = "Unknown\r\n\u001b[31mevent\u2028next" }] }]
    };

    void Because() => _result = Create();

    [Fact]
    void should_not_carry_control_or_line_separator_characters() =>
        _result.Diagnostics.Single().Message.Any(character => char.IsControl(character) || character is '\u2028' or '\u2029').ShouldBeFalse();
}
