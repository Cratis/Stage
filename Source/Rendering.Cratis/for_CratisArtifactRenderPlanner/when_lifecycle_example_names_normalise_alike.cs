// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_lifecycle_example_names_normalise_alike : Specification
{
    const string Source = """
        module Enrollment
          feature Applications
            slice StateChange Register
              command RegisterEnrollment
                enrollmentId Uuid identifier
                eligible Bool
                produces EnrollmentRegistered
                  for enrollmentId
                  eligible = eligible
              event EnrollmentRegistered
                eligible Bool
            slice StateChange Accept
              command AcceptEnrollment
                enrollmentId Uuid identifier
                produces EnrollmentAccepted
                  for enrollmentId
              event EnrollmentAccepted
            slice StateView Overview
              readmodel EnrollmentStatus
                enrollmentId Uuid key
                status String
                eligible Bool
              projection EnrollmentProjection => EnrollmentStatus
                no automap
                from EnrollmentRegistered
                  status = "pending"
                  eligible = eligible
                from EnrollmentAccepted
                  status = "accepted"

        statemachine EnrollmentLifecycle
          follows EnrollmentStatus
          state Pending initial
            on EnrollmentAccepted when eligible == true -> Accepted
          state Accepted final

          specification GuardDeclines
            given EnrollmentRegistered
              for "9c858901-8a57-4791-81fe-4c455b099bc9"
              eligible = false
            when append EnrollmentAccepted
              for "9c858901-8a57-4791-81fe-4c455b099bc9"
            then is Pending

          specification Guard_Declines
            given EnrollmentRegistered
              for "9c858901-8a57-4791-81fe-4c455b099bc9"
              eligible = false
            when append EnrollmentAccepted
              for "9c858901-8a57-4791-81fe-4c455b099bc9"
            then is Pending
        """;

    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = invoice_model.Plan(invoice_model.Compile(Source));

    [Fact] void should_render_the_application() => _plan.Success.ShouldBeTrue();

    [Fact]
    void should_give_each_example_its_own_specification_file() => _plan.Artifacts
        .Select(artifact => artifact.RelativePath)
        .Where(path => path.Contains("/Specifications/EnrollmentLifecycle/", StringComparison.Ordinal))
        .Select(Path.GetFileName)
        .ShouldContainOnly("when_guard_declines.cs", "when_guard_declines_2.cs");
}
#endif
