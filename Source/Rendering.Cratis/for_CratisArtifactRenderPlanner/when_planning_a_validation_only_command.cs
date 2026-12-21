// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Chronicle.EventSequences;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_planning_a_validation_only_command
{
    [Fact]
    public void should_preserve_validation_without_producing_events()
    {
        var model = invoice_model.Compile("""
            module Billing
              feature Invoicing
                slice StateChange Check
                  command CheckInvoice
                    description String
                    validate
                      description not empty
            """);
        var plan = invoice_model.Plan(model);
        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        var assembly = opaque_policy_model.Compile(plan);

        var invalid = validation_body_model.Validate(assembly, "CheckInvoice", string.Empty);
        Assert.Equal("NotEmptyValidator", Assert.Single(invalid.Errors).ErrorCode);

        var commandType = assembly.GetTypes().Single(type => type.Name == "CheckInvoice");
        var command = Activator.CreateInstance(commandType, "Invoice");
        var handler = commandType.GetMethod("Handle");
        Assert.NotNull(handler);
        var outcome = handler.Invoke(command, null);
        Assert.Empty(Assert.IsType<IEnumerable<EventForEventSourceId>>(outcome, exactMatch: false));
    }
}
#endif
