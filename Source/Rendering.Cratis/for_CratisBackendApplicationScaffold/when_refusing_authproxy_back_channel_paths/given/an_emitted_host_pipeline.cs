// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.when_guarding_the_authentication_perimeter.given;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.when_refusing_authproxy_back_channel_paths.given;

public class an_emitted_host_pipeline : Specification
{
    public const string IndexMarker = "synthetic-index-page";
    public const string ReservationLine = "app.Map(\"/.cratis/on-behalf/{**rest}\", (string? rest) => Results.NotFound());";
    protected WebApplication _app = null!;
    protected HttpClient _client = null!;
    string _webRoot = null!;

    protected virtual bool WithPerimeter => false;
    protected virtual bool Reserved => true;

    async Task Establish()
    {
        _webRoot = Path.Combine(Path.GetTempPath(), "stage-995-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_webRoot);
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "index.html"), $"<html>{IndexMarker}</html>");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "Production", WebRootPath = _webRoot });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication(the_emitted_perimeter.Selector)
            .AddScheme<AuthenticationSchemeOptions, stub_authentication>(the_emitted_perimeter.Cookie, _ => { })
            .AddScheme<AuthenticationSchemeOptions, stub_authentication>(the_emitted_perimeter.Bearer, _ => { })
            .AddScheme<AuthenticationSchemeOptions, stub_authentication>(the_emitted_perimeter.OpenIdConnect, _ => { })
            .AddPolicyScheme(the_emitted_perimeter.Selector, null, options => options.ForwardDefaultSelector = the_emitted_perimeter.SelectScheme);
        builder.Services.AddAuthorization();
        builder.Services.AddHealthChecks();
        _app = builder.Build();

        // The same order as the emitted Program.cs.
        if (WithPerimeter)
        {
            the_emitted_perimeter.Use(_app);
        }

        _app.UseDefaultFiles();
        _app.UseStaticFiles();
        _app.MapHealthChecks("/healthz");
        if (Reserved)
        {
            _app.Map("/.cratis/on-behalf/{**rest}", (string? rest) => Results.NotFound());
        }

        _app.MapFallbackToFile("/index.html");
        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    protected async Task<(int Status, string Body, string? ContentType)> Send(HttpMethod method, string path, bool signedIn = false)
    {
        using var request = new HttpRequestMessage(method, path);
        if (signedIn)
        {
            request.Headers.Add("Cookie", "perimeter-session=synthetic-session");
            request.Headers.Add("Origin", the_emitted_perimeter.PublicOrigin);
        }

        using var response = await _client.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(), response.Content.Headers.ContentType?.MediaType);
    }

    async Task Destroy()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        Directory.Delete(_webRoot, true);
    }
}
