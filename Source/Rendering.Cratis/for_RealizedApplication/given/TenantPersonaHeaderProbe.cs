// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.for_RealizedApplication.given;

/// <summary>
/// Calls the generated application over HTTP with its own onboarding registration, so the personas granted are for the tenant Arc runs the command in.
/// </summary>
public static class TenantPersonaHeaderProbe
{
    /// <summary>
    /// Gets the in-application specifications of which tenant a persona is granted for.
    /// </summary>
    public const string Source = """
        // Copyright (c) Cratis. All rights reserved.
        // Licensed under the MIT license. See LICENSE file in the project root for full license information.

        #if DEBUG
        using System.Net;
        using System.Net.Sockets;
        using System.Security.Claims;
        using System.Text;
        using System.Text.Encodings.Web;
        using Cratis.Arc;
        using Cratis.Arc.Authorization;
        using Cratis.Arc.Chronicle.Testing.Commands;
        using Cratis.Arc.Commands;
        using Cratis.Arc.Http;
        using Cratis.Arc.Tenancy;
        using Cratis.Arc.Testing.Commands;
        using Cratis.Chronicle;
        using Cratis.Chronicle.EventSequences;
        using Cratis.Chronicle.ReadModels;
        using Cratis.Types;
        using Lending.GeneratedAuthentication;
        using Lending.GeneratedOnboarding;
        using Microsoft.AspNetCore.Authentication;
        using Microsoft.Extensions.DependencyInjection.Extensions;
        using Microsoft.Extensions.Options;
        using NSubstitute;
        using Xunit;

        namespace Lending.OnboardingAuthorizationProbe;

        /// <summary>
        /// A command anyone who is signed in may send, which answers with the tenant it ran in.
        /// </summary>
        [Command]
        [Authorize]
        public record TellTenant(string Question)
        {
            public string Handle(ITenantIdAccessor tenants) => $"ran in {tenants.Current.Value}";
        }

        /// <summary>
        /// The roles the personas of the model carry.
        /// </summary>
        public enum PersonaRole
        {
            Librarian
        }

        /// <summary>
        /// A command only a librarian may send, which answers with the tenant it ran in.
        /// </summary>
        [Command]
        [Roles(nameof(PersonaRole.Librarian))]
        public record ShelveBook(string Question)
        {
            public string Handle(ITenantIdAccessor tenants) => $"ran in {tenants.Current.Value}";
        }

        public class when_calling_with_a_tenant_header
        {
            const string Tenant = "tenant-b";
            const string Tell = "Lending.OnboardingAuthorizationProbe.TellTenant";
            const string Shelve = "Lending.OnboardingAuthorizationProbe.ShelveBook";

            [Fact]
            public async Task should_not_keep_a_persona_when_the_named_tenants_conflict()
            {
                await using var application = await Application.Start("tenant-a", ["Librarian"]);
                await application.Runs(Shelve, "tenant-a");
                Assert.StartsWith("HTTP/1.1 403", await application.PostWithHeaderLines(Shelve, "tenant-a", Tenant), StringComparison.Ordinal);
                Assert.Equal(HttpStatusCode.Forbidden, (await application.Post(Shelve, $"tenant-a,{Tenant}")).Status);
            }

            [Fact]
            public async Task should_read_the_tenant_from_the_header_arc_is_told_to_use()
            {
                await using var application = await Application.Start(Tenant, ["Librarian"], "x-workspace");
                await application.Runs(Shelve, Tenant);
            }

            [Fact]
            public async Task should_not_grant_a_persona_from_the_header_when_arc_finds_the_tenant_elsewhere()
            {
                await using var application = await Application.Start("tenant-a", ["Librarian"], resolver: TenantResolverType.Claim);
                await application.Runs(Tell, "tenant-a", Tenant);
                await application.Refuses(Shelve, "tenant-a");
            }

            [Fact]
            public async Task should_not_grant_a_persona_from_the_header_when_a_derived_resolver_finds_the_tenant_elsewhere()
            {
                await using var application = await Application.Start("tenant-a", ["Librarian"], configure: services => services.AddSingleton<ITenantIdResolver, Elsewhere>());
                await application.Runs(Tell, "tenant-a", Tenant);
                await application.Refuses(Shelve, "tenant-a");
            }

            [Fact]
            public async Task should_not_grant_a_persona_when_the_header_names_the_value_arc_uses_for_no_tenant()
            {
                await using var application = await Application.Start(TenantId.NotSet.Value, ["Librarian"]);
                await application.Runs(Tell, TenantId.NotSet.Value);
                await application.Refuses(Shelve, TenantId.NotSet.Value);
            }

            sealed class Application : IAsyncDisposable
            {
                readonly WebApplication _app;
                readonly HttpClient _client;
                readonly string _header;
                readonly Dictionary<string, CommandScenario<InviteMemberToTenant>> _tenants;

                Application(WebApplication app, Dictionary<string, CommandScenario<InviteMemberToTenant>> tenants, string header)
                {
                    _app = app;
                    _tenants = tenants;
                    _header = header;
                    _client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(30) };
                }

                public static async Task<Application> Start(string tenant, string[] personas, string header = "x-cratis-tenant-id", TenantResolverType resolver = TenantResolverType.Header, Action<IServiceCollection>? configure = null)
                {
                    var tenants = new Dictionary<string, CommandScenario<InviteMemberToTenant>> { ["tenant-a"] = new(), ["tenant-b"] = new(), [TenantId.NotSet.Value] = new() };
                    var client = Substitute.For<IChronicleClient>();
                    foreach (var (name, scenario) in tenants)
                    {
                        var store = Substitute.For<IEventStore>();
                        store.GetEventSequence(EventSequenceId.Log).Returns(scenario.EventLog);
                        client.GetEventStore("Lending", name).Returns(store);
                    }

                    var builder = OnboardingStartupHost.Create("Development");
                    builder.Configuration["Cratis:Chronicle:EventStore"] = "Lending";

                    // Endpoints, authorization and tenancy are Arc's own here; only the Chronicle transport is missing.
        #pragma warning disable ARCCHR0005
                    builder.AddCratisArc(_ => { }, arc => arc.WithoutControllers());
        #pragma warning restore ARCCHR0005
                    global::Lending.GeneratedOnboarding.Registration.Register(builder);
                    builder.Services.Configure<ArcOptions>(options =>
                    {
                        options.Tenancy.HttpHeader = header;
                        options.Tenancy.ResolverType = resolver;
                    });
                    builder.Services.AddSingleton(client);
                    builder.Services.AddSingleton(Substitute.For<IEventStore>());
                    builder.Services.AddSingleton(Substitute.For<IReadModels>());
                    builder.Services.AddSingleton<IInstancesOf<ICommandResponseValueHandler>>(new KnownInstancesOf<ICommandResponseValueHandler>([]));
                    builder.Services.AddSingleton<ICommandProtectedDecisionSupport>(new NoProtectedDecisions());
                    builder.Services.AddSingleton<IInstancesOf<ICommandExecutionScope>>(new KnownInstancesOf<ICommandExecutionScope>([]));
                    builder.Services.AddAuthentication("AuthProxy").AddScheme<AuthenticationSchemeOptions, SignedIn>("AuthProxy", _ => { });
                    builder.Services.AddAuthorization();
                    configure?.Invoke(builder.Services);

                    var app = OnboardingStartupHost.Build(builder);
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseCratisArc();
                    await app.StartAsync();
                    var application = new Application(app, tenants, header);
                    application.Provision(tenant, personas);
                    return application;
                }

                public void Provision(string tenant, string[] personas)
                {
                    var member = Assert.IsType<MemberIdentity>(MemberIdentity.From(SignedIn.Caller));
                    _tenants[tenant].Given.ForEventSource(member.Key).Events(new OnboardingMemberProvisioned(member.Provider, member.Subject, personas));
                }

                public async Task Runs(string command, string tenant, string? expected = null)
                {
                    var (status, body) = await Post(command, tenant);
                    Assert.True(status == HttpStatusCode.OK, $"Expected 200 but got {status}: {body}");
                    Assert.Contains($"ran in {expected ?? tenant}", body, StringComparison.Ordinal);
                }

                public async Task Refuses(string command, string tenant)
                {
                    var (status, body) = await Post(command, tenant);
                    Assert.True(status == HttpStatusCode.Forbidden, $"Expected 403 but got {status}: {body}");
                    Assert.DoesNotContain("ran in", body, StringComparison.Ordinal);
                }

                public async Task<(HttpStatusCode Status, string Body)> Post(string command, params string[] tenants)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, RouteOf(command))
                    {
                        Content = JsonContent.Create(new { question = "where" })
                    };
                    foreach (var tenant in tenants)
                    {
                        request.Headers.TryAddWithoutValidation(_header, tenant);
                    }

                    using var response = await _client.SendAsync(request);
                    return (response.StatusCode, await response.Content.ReadAsStringAsync());
                }

                // HttpClient folds repeated headers into one line; a caller is free to send several.
                public async Task<string> PostWithHeaderLines(string command, params string[] tenants)
                {
                    const string Body = "{\"question\":\"where\"}";
                    using var connection = new TcpClient();
                    await connection.ConnectAsync(_client.BaseAddress!.Host, _client.BaseAddress.Port);
                    await using var stream = connection.GetStream();
                    var lines = string.Concat(tenants.Select(tenant => $"{_header}: {tenant}\r\n"));
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(
                        $"POST {RouteOf(command)} HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\nContent-Type: application/json\r\nContent-Length: {Body.Length}\r\n{lines}\r\n{Body}"));
                    using var reader = new StreamReader(stream);
                    return await reader.ReadToEndAsync();
                }

                string RouteOf(string command)
                {
                    var route = _app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                        .Single(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == $"Execute{command}").RoutePattern.RawText!;
                    return route.StartsWith('/') ? route : $"/{route}";
                }

                public async ValueTask DisposeAsync()
                {
                    _client.Dispose();
                    await _app.DisposeAsync();
                    foreach (var scenario in _tenants.Values)
                    {
                        scenario.Dispose();
                    }
                }
            }

            // The commands here inject nothing that needs protection. A substitute cannot stand in: it also intercepts the default BeginMethodBody.
            sealed class NoProtectedDecisions : ICommandProtectedDecisionSupport
            {
                public void EnsureSupported(IServiceProvider services)
                {
                }

                public void ValidateCommandDependency(Type dependencyType, object? dependency)
                {
                }
            }

            sealed class Elsewhere(IHttpRequestContextAccessor accessor, IOptions<ArcOptions> options) : HeaderTenantIdResolver(accessor, options), ITenantIdResolver
            {
                string ITenantIdResolver.Resolve() => Tenant;
            }

            sealed class SignedIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
                : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
            {
                // The sign-in also carries an onboarding claim of its own, which must count for nothing, and the claim Arc can find a tenant by.
                internal static ClaimsPrincipal Caller => new(new ClaimsIdentity(
                    [new Claim("urn:cratis:identity:provider-key", "EntraId"), new Claim("urn:cratis:identity:subject", "probe-caller"), new Claim(MemberPersonaClaims.TenantClaimType, Tenant), new Claim("tenant_id", Tenant)], "AuthProxy"));

                protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Success(new(Caller, Scheme.Name)));
            }
        }

        internal static class OnboardingStartupHost
        {
            internal static WebApplicationBuilder Create(string environment)
            {
                var builder = WebApplication.CreateBuilder(new WebApplicationOptions
                {
                    EnvironmentName = environment,
                    ContentRootPath = AppContext.BaseDirectory
                });
                // The services that need the Chronicle client are never used here.
                builder.Host.UseDefaultServiceProvider(options => options.ValidateOnBuild = false);
                builder.WebHost.UseUrls("http://127.0.0.1:0");
                builder.Configuration["Cratis:Environment:onboarding.email.sender"] = "sender@example.com";
                builder.Configuration["Cratis:Environment:onboarding.email.server.host"] = "localhost";
                builder.Configuration["Cratis:Environment:onboarding.email.server.port"] = "25";
                return builder;
            }

            internal static WebApplication Build(WebApplicationBuilder builder)
            {
                builder.Services.RemoveAll<IHostedService>();
                return builder.Build();
            }
        }
        #endif
        """;
}
