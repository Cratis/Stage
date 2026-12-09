// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_OidcPublishedHost;

public class when_authorizing_a_selected_endpoint : given.a_published_oidc_host
{
    RequestDelegate _pipeline = null!;

    void Establish()
    {
        _app.MapGet("/staff", () => Results.NoContent()).RequireAuthorization(policy => policy.RequireRole("Staff"));
        IApplicationBuilder pipeline = _app;
        pipeline.UseEndpoints(_ => { });
        _pipeline = pipeline.Build();
    }

    [Theory]
    [InlineData("Visitor", StatusCodes.Status403Forbidden)]
    [InlineData("Staff", StatusCodes.Status204NoContent)]
    async Task should_enforce_the_selected_endpoints_role(string role, int expectedStatus)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/staff";
        SignIn(context, role);

        await _pipeline(context);

        context.Response.StatusCode.ShouldEqual(expectedStatus);
    }
}
