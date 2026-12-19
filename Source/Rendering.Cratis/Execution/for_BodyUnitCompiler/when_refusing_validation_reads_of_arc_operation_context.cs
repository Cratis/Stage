// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Execution.for_BodyUnitCompiler;

public class when_refusing_validation_reads_of_arc_operation_context : Specification
{
    [Theory]
    [InlineData("context.CausedBy.Subject")]
    [InlineData("context.Tenant.Value")]
    void should_refuse_the_rule_for_standalone_execution(string read)
    {
        var loaded = validation_body_model.Load(validation_body_model.Command($"return {read} != \"denied\";"));
        var entry = BodyUnitCompiler.Compile(loaded, AppContext.BaseDirectory).Entries.Single();

        (entry.Admitted, entry.DiagnosticCode).ShouldEqual((false, "STAGE-ESM-015"));
    }
}
