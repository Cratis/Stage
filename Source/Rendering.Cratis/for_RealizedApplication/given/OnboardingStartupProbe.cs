// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.for_RealizedApplication.given;

/// <summary>
/// Exercises the rendered onboarding startup configuration without Chronicle or a mail server.
/// </summary>
public static class OnboardingStartupProbe
{
    /// <summary>
    /// Gets the specification compiled with the rendered offering.
    /// </summary>
    public const string WithOffering = """
        // Copyright (c) Cratis. All rights reserved.
        // Licensed under the MIT license. See LICENSE file in the project root for full license information.

        #if DEBUG
        using Cratis.Showrunner.BoxOffice;
        using Microsoft.Extensions.Options;
        using Xunit;

        namespace Lending.OnboardingAuthorizationProbe;

        public class when_starting_with_an_offering
        {
            const string ProductAudience = "Showrunner:ProductAudience";

            [Theory]
            [InlineData(Environments.Production, null, null, null)]
            [InlineData(Environments.Staging, " ", null, null)]
            [InlineData(Environments.Development, null, null, "lending")]
            [InlineData(Environments.Production, "configured", null, "configured")]
            [InlineData(Environments.Production, "configured", "from-code", "from-code")]
            public async Task should_only_start_with_an_effective_product_audience(
                string environment, string? configured, string? fromCode, string? expected)
            {
                var builder = OnboardingStartupHost.Create(environment);
                builder.Configuration[ProductAudience] = configured;
                global::Lending.GeneratedOnboarding.Registration.Register(builder);
                if (fromCode is not null)
                {
                    builder.Services.Configure<BoxOfficeOptions>(options => options.ProductAudience = fromCode);
                }

                await using var app = OnboardingStartupHost.Build(builder);
                if (expected is null)
                {
                    var failure = await Record.ExceptionAsync(() => app.StartAsync());
                    Assert.NotNull(failure);
                    Assert.Contains(ProductAudience, failure.Message, StringComparison.Ordinal);
                    return;
                }

                await app.StartAsync();
                Assert.Equal(expected, app.Services.GetRequiredService<IOptions<BoxOfficeOptions>>().Value.ProductAudience);
                await app.StopAsync();
            }

            [Theory]
            [InlineData(null, "direct")]
            [InlineData("configured", "configured")]
            public async Task should_report_to_the_effective_operator_audience(string? configured, string expected)
            {
                var builder = OnboardingStartupHost.Create(Environments.Production);
                builder.Configuration[ProductAudience] = "product";
                builder.Configuration["Showrunner:OperatorAudience"] = configured;
                global::Lending.GeneratedOnboarding.Registration.Register(builder);

                await using var app = OnboardingStartupHost.Build(builder);
                Assert.Equal(expected, app.Services.GetRequiredService<IOptions<BoxOfficeOptions>>().Value.OperatorAudience);
            }
        }
        #endif
        """;

    /// <summary>
    /// Gets the shared host setup used to exercise onboarding startup without its external services.
    /// </summary>
    public const string Host = """
        // Copyright (c) Cratis. All rights reserved.
        // Licensed under the MIT license. See LICENSE file in the project root for full license information.

        #if DEBUG
        using Microsoft.Extensions.DependencyInjection.Extensions;

        namespace Lending.OnboardingAuthorizationProbe;

        internal static class OnboardingStartupHost
        {
            internal static WebApplicationBuilder Create(string environment)
            {
                var builder = WebApplication.CreateBuilder(new WebApplicationOptions
                {
                    EnvironmentName = environment,
                    ContentRootPath = AppContext.BaseDirectory
                });
                // This host exercises startup validation, not the services that need the Chronicle client.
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
