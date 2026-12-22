// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Cratis.Arc;
using Cratis.Arc.Authorization;
using Cratis.Arc.Exceptions;
using Cratis.Arc.Queries;
using Cratis.Arc.Queries.ModelBound;
using Cratis.Screenplay.Api;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Types;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_calling_an_unimplemented_query
{
    [Fact]
    async Task should_answer_501_on_the_original_routes_only_after_authorizing_the_caller()
    {
        var source = a_protected_collection_model.Source
            .Replace("query AllInvoices => observable InvoiceSummary[]\n", "query AllInvoices => InvoiceSummary[]\n        authorize Clerks\n", StringComparison.Ordinal)
            .Replace("query FilteredById => observable InvoiceSummary[]\n", "query FilteredById => InvoiceSummary[]\n        authorize Clerks\n", StringComparison.Ordinal)
            .Replace("status String", "status DateTime", StringComparison.Ordinal);
        var model = invoice_model.Compile(source);
        var plan = invoice_model.Plan(model);
        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics));
        var assembly = RenderedOutput.Load(member_collision_model.Files(plan));
        var routes = ApiDescription.For(model, ApiConventions.Cratis).Operations
            .Where(operation => operation.Kind == ApiOperationKind.Query && operation.Method == "GET")
            .ToDictionary(operation => operation.Name, operation => operation.Route, StringComparer.Ordinal);

        var settings = plan.Artifacts.Single(artifact => artifact.RelativePath == "appsettings.json");
        using var document = JsonDocument.Parse(settings.Bytes.AsMemory());
        var endpoints = JsonSerializer.Deserialize<ArcOptions>(document.RootElement.GetProperty("Cratis").GetProperty("Arc").GetRawText());
        Assert.NotNull(endpoints);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        // This host exercises endpoint dispatch and throwing bodies, without registering a Chronicle store.
#pragma warning disable ARCCHR0005
        builder.AddCratisArc(
            options =>
            {
                options.GeneratedApis = endpoints.GeneratedApis;
                options.ExposeExceptionDetails = true;
            },
            arc => arc.WithoutControllers());
#pragma warning restore ARCCHR0005
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, Credentials>("Test", _ => { });
        builder.Services.AddAuthorization();
        var registration = assembly.GetTypes().Single(type => type.FullName?.EndsWith(".GeneratedPolicies.Registration", StringComparison.Ordinal) == true);
        var register = registration.GetMethod("Register");
        Assert.NotNull(register);
        register.Invoke(null, [builder.Services]);
        var readModel = assembly.GetTypes().Single(type => type.Name == "InvoiceSummary");
        builder.Services.AddSingleton<IQueryPerformerProviders>(services => Catalog(readModel, routes.Keys, services));
        var mapper = Assert.IsAssignableFrom<IExceptionResponseMapper>(Activator.CreateInstance(assembly.GetTypes().Single(type => type.IsAssignableTo(typeof(IExceptionResponseMapper)))));
        builder.Services.AddSingleton<IInstancesOf<IExceptionResponseMapper>>(new KnownInstancesOf<IExceptionResponseMapper>([mapper]));
        Assert.False(mapper.TryMap(new NotSupportedException("Unrelated failure"), out _));
        Assert.False(mapper.TryMap(new InvalidOperationException("STAGE-DEGRADE-002"), out _));

        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseCratisArc();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(10) };
        var snapshot = $"{routes["FilteredById"]}?invoiceId=one&status=2026-01-01T00%3A00%3A00Z";
        var live = $"{routes["FilteredInvoices"]}?status=2026-01-01T00%3A00%3A00Z&waitForFirstResult=true";
        using var supported = await client.GetAsync(routes["AllInvoices"]);
        using var denied = await client.GetAsync(snapshot);
        Assert.True(supported.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        Assert.Equal(supported.StatusCode, denied.StatusCode);

        client.DefaultRequestHeaders.Add("X-Test-Caller", "clerk");
        foreach (var route in new[] { snapshot, live })
        {
            using var response = await client.GetAsync(route);
            Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains("stage_not_implemented", body, StringComparison.Ordinal);
            Assert.DoesNotContain("STAGE-DEGRADE-002", body, StringComparison.Ordinal);
            Assert.DoesNotContain(nameof(NotSupportedException), body, StringComparison.Ordinal);
        }
    }

    static IQueryPerformerProviders Catalog(Type readModel, IEnumerable<string> names, IServiceProvider services)
    {
        var performers = names.Select(name =>
        {
            var method = readModel.GetMethod(name);
            Assert.NotNull(method);
            return (IQueryPerformer)new ModelBoundQueryPerformer(
                readModel,
                readModel.ToString(),
                method,
                services.GetRequiredService<IServiceProviderIsService>(),
                services.GetRequiredService<IServiceScopeFactory>(),
                scope => scope.GetRequiredService<IAuthorizationEvaluator>());
        }).ToArray();
        var catalog = Substitute.For<IQueryPerformerProviders>();
        catalog.Performers.Returns(performers);
        catalog.TryGetPerformersFor(Arg.Any<FullyQualifiedQueryName>(), out Arg.Any<IQueryPerformer?>()).Returns(call =>
        {
            var found = performers.SingleOrDefault(performer => performer.FullyQualifiedName == call.Arg<FullyQualifiedQueryName>());
            call[1] = found;
            return found is not null;
        });
        return catalog;
    }

    sealed class Credentials(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(
            Request.Headers["X-Test-Caller"].FirstOrDefault() is { } caller
                ? AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, caller)], Scheme.Name)), Scheme.Name))
                : AuthenticateResult.NoResult());
    }
}
#endif
