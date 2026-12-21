// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_expecting_a_never_written_optional_read_model_member_to_be_null : Specification
{
    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = invoice_model.Plan(invoice_model.Compile(
        when_expecting_a_cleared_optional_read_model_member.Source.Replace("          linkedTo = null", "          archivedAt = null", StringComparison.Ordinal)));

    [Fact]
    void should_refuse_the_unobservable_null_comparison() =>
        _plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-ESM-011" && diagnostic.Message.Contains("unset properties", StringComparison.Ordinal));
}
