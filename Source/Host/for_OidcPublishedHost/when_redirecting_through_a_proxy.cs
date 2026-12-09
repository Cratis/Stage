// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.Specifications;
using Cratis.Stage.Host.Published;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Xunit;

namespace Cratis.Stage.Host.for_OidcPublishedHost;

public class when_redirecting_through_a_proxy : given.a_published_oidc_host
{
    RequestDelegate _pipeline = null!;

    async Task Establish()
    {
        _values["Stage:Published:TrustedProxies:0"] = "127.0.0.1";
        await BuildHost();
        var oidc = _app.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(PublishedAuthentication.Oidc);
        oidc.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(new OpenIdConnectConfiguration
        {
            AuthorizationEndpoint = "https://idp.example/authorize",
            EndSessionEndpoint = "https://idp.example/logout"
        });
        _app.MapGet("/leave", context => context.SignOutAsync(PublishedAuthentication.Oidc));
        _pipeline = BuildPipeline();
    }

    [Theory]
    [InlineData("127.0.0.1", false, "https://app.example/apps/stage/signin-oidc")]
    [InlineData("127.0.0.1", true, "https://app.example/apps/stage/signout-callback-oidc")]
    [InlineData("203.0.113.10", false, "https://app.example/signin-oidc")]
    async Task should_use_the_configured_origin_and_only_a_trusted_prefix(string peer, bool signOut, string expectedCallback)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Request.Method = HttpMethods.Get;
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("internal.example");
        context.Request.Path = signOut ? "/leave" : "/";
        context.Request.Headers.Accept = "text/html";
        context.Request.Headers["X-Forwarded-Host"] = "edge.example";
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        context.Request.Headers["X-Forwarded-Prefix"] = "/apps/stage";
        if (signOut)
        {
            SignIn(context, "Staff");
        }

        await _pipeline(context);

        context.Response.StatusCode.ShouldEqual(StatusCodes.Status302Found);
        var location = new Uri(context.Response.Headers.Location.ToString());
        var parameter = signOut ? "post_logout_redirect_uri" : "redirect_uri";
        QueryHelpers.ParseQuery(location.Query)[parameter].ToString().ShouldEqual(expectedCallback);
    }
}
