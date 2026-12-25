// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Cratis.Arc;
using Cratis.Arc.Authorization;
using Cratis.Arc.Commands;
using Cratis.Arc.Commands.ModelBound;
using Cratis.Arc.Exceptions;
using Cratis.Arc.Queries;
using Cratis.Arc.Queries.ModelBound;
using Cratis.Screenplay.Api;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Types;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
            .Replace("require authenticated", "require role \"clerk\"", StringComparison.Ordinal)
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

        var builder = CreateHost(plan, assembly);
        var readModel = assembly.GetTypes().Single(type => type.Name == "InvoiceSummary");
        builder.Services.AddSingleton<IQueryPerformerProviders>(services => Catalog(readModel, routes.Keys, services));
        var mapper = Mapper(assembly);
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

        client.DefaultRequestHeaders.Add("X-Test-Caller", "visitor");
        foreach (var route in new[] { snapshot, live })
        {
            using var wrongRole = await client.GetAsync(route);
            Assert.True(wrongRole.StatusCode == HttpStatusCode.Forbidden, $"Expected 403 but got {wrongRole.StatusCode}: {await wrongRole.Content.ReadAsStringAsync()}");
        }

        client.DefaultRequestHeaders.Remove("X-Test-Caller");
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

    [Fact]
    async Task should_deny_an_unimplemented_command_before_mapping_and_never_append()
    {
        var source = "policy OrderClerks\n  require role \"clerk\"\n" + handler_model.Source
            .Replace("command PlaceOrder\n", "command PlaceOrder\n        authorize OrderClerks\n", StringComparison.Ordinal);
        var request = with_a_described_handler.Request(source);
        var plan = handler_model.Plan(request);
        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics));
        var assembly = RenderedOutput.Load(member_collision_model.Files(plan));
        var builder = CreateHost(plan, assembly);
        var route = ApiDescription.For(request.Model, ApiConventions.Cratis).Operations
            .Single(operation => operation.Name == "PlaceOrder" && operation.Method == "POST").Route;
        var command = assembly.GetTypes().Single(type => type.Name == "PlaceOrder");
        var method = command.GetMethod("Handle");
        Assert.NotNull(method);
        var handler = new ModelBoundCommandHandler(command, method);
        var catalog = Substitute.For<ICommandHandlerProviders>();
        catalog.Handlers.Returns([handler]);
        catalog.TryGetHandlerFor(Arg.Any<object>(), out Arg.Any<ICommandHandler?>()).Returns(call =>
        {
            call[1] = handler;
            return true;
        });
        builder.Services.AddSingleton(catalog);
        builder.Services.AddSingleton<IInstancesOf<IExceptionResponseMapper>>(new KnownInstancesOf<IExceptionResponseMapper>([Mapper(assembly)]));

        // Chronicle appends returned events through command response value handling. No value may reach that boundary.
        var appends = Substitute.For<ICommandResponseValueHandlers>();
        appends.CanHandle(Arg.Any<CommandContext>(), Arg.Any<object>()).Returns(true);
        builder.Services.AddSingleton(appends);

        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseCratisArc();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(10) };
        var payload = new { orderId = Guid.NewGuid(), name = "order" };
        using var anonymous = await client.PostAsJsonAsync(route, payload);
        Assert.True(anonymous.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        client.DefaultRequestHeaders.Add("X-Test-Caller", "visitor");
        using var denied = await client.PostAsJsonAsync(route, payload);
        Assert.True(denied.StatusCode == HttpStatusCode.Forbidden, $"Expected 403 but got {denied.StatusCode}: {await denied.Content.ReadAsStringAsync()}");

        client.DefaultRequestHeaders.Remove("X-Test-Caller");
        client.DefaultRequestHeaders.Add("X-Test-Caller", "clerk");
        using var response = await client.PostAsJsonAsync(route, payload);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.NotImplemented, $"Expected 501 but got {response.StatusCode}: {body}");
        Assert.Contains("stage_not_implemented", body, StringComparison.Ordinal);
        Assert.DoesNotContain("STAGE-DEGRADE-002", body, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(NotSupportedException), body, StringComparison.Ordinal);
        Assert.Empty(appends.ReceivedCalls());
    }

    internal static WebApplicationBuilder CreateHost(ArtifactRenderPlan plan, System.Reflection.Assembly assembly)
    {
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
        // Use only the generated command/query catalogs; Arc validates all discovered operations at startup.
        builder.Services.RemoveAll<ICommandHandlerProviders>();
        builder.Services.RemoveAll<IQueryPerformerProviders>();
        var commands = Substitute.For<ICommandHandlerProviders>();
        commands.Handlers.Returns([]);
        var queries = Substitute.For<IQueryPerformerProviders>();
        queries.Performers.Returns([]);
        builder.Services.AddSingleton(commands);
        builder.Services.AddSingleton(queries);

        // Arc.Chronicle contributes execution scopes that need its store, and Arc creates them before it authorizes a command.
        builder.Services.AddSingleton<IInstancesOf<ICommandExecutionScope>>(new KnownInstancesOf<ICommandExecutionScope>([]));
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, Credentials>("Test", _ => { });
        builder.Services.AddAuthorization();
        var registration = assembly.GetTypes().Single(type => type.FullName?.EndsWith(".GeneratedPolicies.Registration", StringComparison.Ordinal) == true);
        var register = registration.GetMethod("Register");
        Assert.NotNull(register);
        register.Invoke(null, [builder.Services]);
        return builder;
    }

    static IExceptionResponseMapper Mapper(System.Reflection.Assembly assembly) =>
        Assert.IsType<IExceptionResponseMapper>(Activator.CreateInstance(assembly.GetTypes().Single(type => type.IsAssignableTo(typeof(IExceptionResponseMapper)))), exactMatch: false);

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
                ? AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, caller), new Claim(ClaimTypes.Role, caller)], Scheme.Name)), Scheme.Name))
                : AuthenticateResult.NoResult());
    }
}
#endif
