// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_a_code_policy_authorizes_a_command_with_a_generated_value : Specification
{
    const string Source = """
        concept OrderId : String
          generate ulid
        policy ShopAccess
          ```csharp
          return true;
          ```
        module Sales
          feature Ordering
            slice StateChange PlaceOrder
              command PlaceOrder
                orderId OrderId generated identifier
                label String
                authorize ShopAccess
                produces OrderPlaced
                  for orderId
                  label = label
              event OrderPlaced
                label String
        """;

    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = invoice_model.Plan(invoice_model.Compile(Source));

    [Fact]
    void should_render_the_typed_policy_context() =>
        _plan.Diagnostics.Where(diagnostic => diagnostic.Code == "STAGE-ESM-021").Select(diagnostic => diagnostic.Message).ShouldBeEmpty();

    [Fact]
    void should_report_no_errors_other_than_the_unverified_policy_body() =>
        _plan.Diagnostics.Where(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Code != "STAGE-ESM-020").Select(diagnostic => $"{diagnostic.Code} {diagnostic.Message}").ShouldBeEmpty();
}
