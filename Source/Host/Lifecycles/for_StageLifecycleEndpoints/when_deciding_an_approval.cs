// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.AspNetCore.Http;
using Xunit;

namespace Cratis.Stage.Host.Lifecycles.for_StageLifecycleEndpoints;

public class when_deciding_an_approval
{
    [Theory]
    [InlineData(ApprovalResult.Decided, StatusCodes.Status202Accepted)]
    [InlineData(ApprovalResult.Conflict, StatusCodes.Status409Conflict)]
    [InlineData(ApprovalResult.NotWaiting, StatusCodes.Status404NotFound)]
    public void should_respond_with_the_status_of_what_came_of_it(ApprovalResult result, int status) =>
        Assert.Equal(status, ((IStatusCodeHttpResult)StageLifecycleEndpoints.Respond(result)).StatusCode);
}
