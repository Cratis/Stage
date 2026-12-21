// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_expecting_a_cleared_optional_read_model_member : Specification
{
    internal const string Source = """
        concept OrderId : String
          generate ulid
        module Sales
          feature Ordering
            slice StateChange LinkOrder
              command LinkOrder
                orderId OrderId identifier
                otherId OrderId
                produces OrderLinked
                  for orderId
                  otherId = otherId
              event OrderLinked
                otherId OrderId
            slice StateChange UnlinkOrder
              command UnlinkOrder
                orderId OrderId identifier
                note String
                produces OrderUnlinked
                  for orderId
                  note = note
              event OrderUnlinked
                note String
            slice StateView OrderLinks
              readmodel OrderLinks
                orderId OrderId key
                linkedTo OrderId optional
                archivedAt String optional
              projection OrderLinksProjection => OrderLinks
                from OrderLinked
                  orderId = $eventSourceId
                  linkedTo = otherId
                from OrderUnlinked
                  clear linkedTo
              specification UnlinkClearsTheLink
                given OrderLinked
                  for "01ARZ3NDEKTSV4RRFFQ69G5FAA"
                  otherId = "01ARZ3NDEKTSV4RRFFQ69G5FBB"
                when append OrderUnlinked
                  for "01ARZ3NDEKTSV4RRFFQ69G5FAA"
                  note = "x"
                then readmodel OrderLinks
                  orderId = "01ARZ3NDEKTSV4RRFFQ69G5FAA"
                  linkedTo = null
        """;

    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = invoice_model.Plan(invoice_model.Compile(Source));

    [Fact]
    void should_not_refuse_the_specification() =>
        _plan.Diagnostics.Where(diagnostic => diagnostic.Code == "STAGE-ESM-011").Select(diagnostic => diagnostic.Message).ShouldBeEmpty();

    [Fact]
    void should_assert_the_cleared_member_is_null() =>
        _plan.Artifacts.Select(artifact => System.Text.Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))
            .ShouldContain(text => text.Contains(".LinkedTo.ShouldEqual(null)", StringComparison.Ordinal));
}
