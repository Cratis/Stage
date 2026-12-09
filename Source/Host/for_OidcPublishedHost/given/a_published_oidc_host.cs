// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Stage.Host.Published;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace Cratis.Stage.Host.for_OidcPublishedHost.given;

public class a_published_oidc_host : an_oidc_configuration
{
    DirectoryInfo _directory = null!;
    protected WebApplication _app = null!;

    protected async Task BuildHost()
    {
        _directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(_directory.FullName, "model.play");
        await File.WriteAllTextAsync(path, Cratis.Stage.Api.for_SceneSynthesizer.given.a_scene_model.Source);
        string[] arguments = [.. _values.Select(value => $"--{value.Key}={value.Value}")];
        (_app, _) = await SemanticHost.Build(arguments, path, hostMode: StageHostMode.Published);
    }

    protected RequestDelegate BuildPipeline()
    {
        IApplicationBuilder pipeline = _app;
        pipeline.UseEndpoints(_ => { });
        return pipeline.Build();
    }

    protected void SignIn(HttpContext context, string role)
    {
        var options = _app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(PublishedAuthentication.Cookie);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], PublishedAuthentication.Cookie);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), PublishedAuthentication.Cookie);
        context.Request.Headers.Cookie = $"{options.Cookie.Name}={options.TicketDataFormat.Protect(ticket)}";
    }

    async Task Destroy()
    {
        await _app.DisposeAsync();
        _directory.Delete(true);
    }
}
