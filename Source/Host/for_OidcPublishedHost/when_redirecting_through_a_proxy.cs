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

[Collection(nameof(forwarded_headers_environment))]
public class when_redirecting_through_a_proxy : given.a_published_oidc_host
{
    async Task<RequestDelegate> BuildProxyPipeline(bool configuredProxy)
    {
        if (configuredProxy)
        {
            _values["Stage:Published:TrustedProxies:0"] = "127.0.0.1";
        }

        _values["AllowedHosts"] = "app.example;internal.example";
        const string variable = "ASPNETCORE_FORWARDEDHEADERS_ENABLED";
        var previous = Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable, configuredProxy ? "false" : "true");
            await BuildHost();
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
        }

        var oidc = _app.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(PublishedAuthentication.Oidc);
        oidc.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(new OpenIdConnectConfiguration
        {
            AuthorizationEndpoint = "https://idp.example/authorize",
            EndSessionEndpoint = "https://idp.example/logout"
        });
        _app.MapGet("/leave", context => context.SignOutAsync(PublishedAuthentication.Oidc));

        // Run the startup filters that normally wrap the app's middleware when the web server starts.
        var app = BuildPipeline();
        var outer = new ApplicationBuilder(_app.Services);
        var configure = _app.Services.GetServices<IStartupFilter>().Reverse().Aggregate<IStartupFilter, Action<IApplicationBuilder>>(
            builder => builder.Run(app),
            (next, filter) => filter.Configure(next));
        configure(outer);
        return outer.Build();
    }

    [Theory]
    [InlineData(true, "127.0.0.1", false, "https://app.example/apps/stage/signin-oidc")]
    [InlineData(true, "127.0.0.1", true, "https://app.example/apps/stage/signout-callback-oidc")]
    [InlineData(true, "203.0.113.10", false, "https://app.example/signin-oidc")]
    [InlineData(false, "203.0.113.10", false, "https://app.example/signin-oidc")]
    async Task should_use_the_configured_origin_and_only_a_trusted_prefix(bool configuredProxy, string peer, bool signOut, string expectedCallback)
    {
        var pipeline = await BuildProxyPipeline(configuredProxy);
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

        await pipeline(context);

        context.Response.StatusCode.ShouldEqual(StatusCodes.Status302Found);
        var location = new Uri(context.Response.Headers.Location.ToString());
        var parameter = signOut ? "post_logout_redirect_uri" : "redirect_uri";
        QueryHelpers.ParseQuery(location.Query)[parameter].ToString().ShouldEqual(expectedCallback);
    }

    [CollectionDefinition(nameof(forwarded_headers_environment), DisableParallelization = true)]
    public class forwarded_headers_environment;
}
