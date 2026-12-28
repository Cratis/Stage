// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using System.Xml.Linq;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Semantics.for_ProvidedValues.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_ProvidedValues;

public class when_building_availability(when_building_availability.context fixture) : IClassFixture<when_building_availability.context>
{
    [Fact] void should_build_debug_without_warnings() => fixture.DebugWarnings.ShouldBeEmpty();
    [Fact] void should_build_release_without_warnings() => fixture.ReleaseWarnings.ShouldBeEmpty();
    [Fact] void should_run_the_generated_specifications() => fixture.Results.Length.ShouldEqual(16);
    [Fact] void should_pass_every_generated_specification() => fixture.Results.Select(result => result.Outcome).Distinct().ShouldContainOnly(["Passed"]);

    [Fact] void should_generate_a_screen_gate() => fixture.GeneratedScreenParts.ShouldBeTrue();
    [Fact] void should_generate_a_rehearsal_gate() => fixture.GeneratedRehearsals.ShouldBeTrue();
    [Fact] void should_not_suppress_obsolete_members() => fixture.Suppressions.ShouldBeEmpty();

    public class context : a_generated_application
    {
        public string DebugWarnings { get; private set; } = null!;
        public string ReleaseWarnings { get; private set; } = null!;
        public bool GeneratedScreenParts { get; private set; }
        public bool GeneratedRehearsals { get; private set; }
        public string[] Suppressions { get; private set; } = null!;
        public ImmutableArray<GeneratedTestResult> Results { get; private set; }

        protected override ArtifactRenderPlan CreatePlan() => a_fleet_model.Plan(a_gated_fleet_model.Compile());

        async Task Because()
        {
            GeneratedScreenParts = GeneratedFileExists(Path.Combine("GeneratedAvailability", "ScreenParts.cs"));
            GeneratedRehearsals = GeneratedFileExists(Path.Combine("GeneratedRehearsals", "Registration.cs"));
            Suppressions =
            [
                .. new[] { "*.cs", "*.csproj", "*.props", "*.targets", ".editorconfig" }
                    .SelectMany(GeneratedFiles)
                    .Where(file => ReadGeneratedFile(file).Contains("CS0618", StringComparison.Ordinal))
            ];
            AddGeneratedSpecification("when_gating_parts_on_audiences.cs", """
                #if DEBUG
                using Cratis.Arc.Availability;
                using Cratis.Arc.Availability.Audiences;
                using Cratis.Arc.Availability.Context;
                using Cratis.Specifications;
                using Microsoft.Extensions.DependencyInjection;
                using Microsoft.Extensions.Hosting;
                using Xunit;

                namespace Fleet;

                public class when_gating_parts_on_audiences : Specification
                {
                    object? _plusDataQuality;
                    object? _otherDataQuality;
                    object? _betaCommand;
                    object? _withdrawn;
                    object? _scope;

                    async Task Because()
                    {
                        var source = new InMemoryAudienceSource();
                        await source.Grant(AudienceLevel.Tenant, "plus-tenant", "Plus");
                        await source.Grant(AudienceLevel.Tenant, "beta-tenant", "Beta");
                        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
                        builder.Services.AddSingleton<IAudienceSource>(source);
                        global::Fleet.GeneratedProvides.Registration.Register(builder.Services);
                        global::Fleet.GeneratedAvailability.Registration.Register(builder);
                        using var provider = builder.Services.BuildServiceProvider();

                        var catalog = provider.GetRequiredService<AvailabilityCatalog>();
                        var values = provider.GetRequiredService<ContextValueCatalog>();
                        var audiences = provider.GetRequiredService<IAudienceResolver>();
                        var evaluator = new AvailabilityEvaluator(catalog);

                        async Task<object?> Evaluate(AvailabilityExpression gate, string tenant)
                        {
                            var resolver = values.CreateResolver(
                                ContextScope.Of("Fleet", "Vessels", "Vessels"),
                                null,
                                async cancellationToken => await audiences.Resolve(new AudienceSubject(tenant, null), cancellationToken));
                            return (await evaluator.Evaluate(gate, resolver)).Outcome;
                        }

                        var dataQuality = new AvailableWith("DataQuality");
                        _plusDataQuality = await Evaluate(dataQuality, "plus-tenant");
                        _otherDataQuality = await Evaluate(dataQuality, "beta-tenant");
                        _betaCommand = await Evaluate(new AvailabilityOr([new AvailableForAudience("Plus"), new AvailableForAudience("Beta")]), "beta-tenant");
                        await source.Withdraw(AudienceLevel.Tenant, "plus-tenant", "Plus");
                        _withdrawn = await Evaluate(dataQuality, "plus-tenant");
                        _scope = string.Join("/", provider.GetRequiredService<ArcAvailabilityOptions>().ScopeFor(typeof(global::Fleet.Fleet.Vessels.RegisterVessel.RegisterVessel)).Path);
                    }

                    [Fact] void should_open_a_block_for_a_tenant_in_its_audience_once_the_provided_value_matches() => Assert.Equal(AvailabilityOutcome.Available, _plusDataQuality);
                    [Fact] void should_keep_a_block_closed_for_a_tenant_outside_its_audience() => Assert.Equal(AvailabilityOutcome.Unavailable, _otherDataQuality);
                    [Fact] void should_open_a_command_for_either_audience() => Assert.Equal(AvailabilityOutcome.Available, _betaCommand);
                    [Fact] void should_close_a_block_once_the_audience_is_withdrawn() => Assert.Equal(AvailabilityOutcome.Unavailable, _withdrawn);
                    [Fact] void should_scope_a_part_by_its_slice() => Assert.Equal("Fleet/Vessels/RegisterVessel", _scope);
                }
                #endif
                """);
            AddGeneratedSpecification("hand_added_types.cs", """
                #if DEBUG
                namespace Fleet.Fleet.Vessels
                {
                    public class HandAdded;
                }

                namespace Fleet.Fleet.Vessels.Beneath
                {
                    public class HandAdded;
                }

                namespace Fleet.Fleet.VesselsArchive
                {
                    public class HandAdded;

                    public class WithoutGate;

                    [global::Fleet.GeneratedAvailability.ScopeGate("Fleet.Fleet.Vessels")]
                    public class WithGateOfAnotherNamespace;
                }
                #endif
                """);
            AddGeneratedSpecification("when_gating_namespaces.cs", """
                #if DEBUG
                using Cratis.Arc.Availability;
                using Cratis.Arc.Availability.Audiences;
                using Cratis.Arc.Availability.Suspensions;
                using Cratis.Showrunner.GuestList;
                using Cratis.Specifications;
                using Cratis.Types;
                using Microsoft.Extensions.DependencyInjection;
                using Microsoft.Extensions.Hosting;
                using Microsoft.Extensions.Options;
                using NSubstitute;
                using Xunit;

                namespace Fleet;

                public class when_gating_namespaces : Specification
                {
                    const string ProductId = "57abc060-3143-4a81-90cb-46a0ce84c047";
                    const string Module = "for Customer";
                    const string Feature = "with DataQuality";
                    const string Slice = "for Beta";
                    const string Command = "any(for Plus,all(for Beta,not Preview))";

                    string[] _command = [];
                    string[] _handAdded = [];
                    string[] _beneath = [];
                    string[] _sibling = [];
                    string[] _scopes = [];
                    AvailabilityVerdict _withModuleAudience;
                    AvailabilityVerdict _withoutModuleAudience;
                    Exception? _completeStartup;
                    Exception? _incompleteStartup;
                    string? _defaultProduct;
                    string? _configuredProduct;

                    async Task Because()
                    {
                        var command = typeof(global::Fleet.Fleet.Vessels.RegisterVessel.RegisterVessel);
                        var types = global::Cratis.Types.Types.Instance;
                        using var provider = await Build(types, "customer");
                        var gate = (ArcAvailabilityGate)provider.GetRequiredService<IAvailabilityGate>();
                        _command = Describe(gate.GatesOf(command));
                        _handAdded = Describe(gate.GatesOf(typeof(global::Fleet.Fleet.Vessels.HandAdded)));
                        _beneath = Describe(gate.GatesOf(typeof(global::Fleet.Fleet.Vessels.Beneath.HandAdded)));
                        _sibling = Describe(gate.GatesOf(typeof(global::Fleet.Fleet.VesselsArchive.HandAdded)));
                        _scopes = [.. gate.Scopes.Select(scope => $"{scope.Namespace}: {Describe(scope.Gate)}").Order(StringComparer.Ordinal)];
                        _withModuleAudience = await Decide(provider, command);
                        _defaultProduct = provider.GetRequiredService<IOptions<GuestListOptions>>().Value.Product.Value;
                        _completeStartup = await Start(types);

                        using var outsider = await Build(types, "outsider", ProductId);
                        _configuredProduct = outsider.GetRequiredService<IOptions<GuestListOptions>>().Value.Product.Value;
                        _withoutModuleAudience = await Decide(outsider, command);

                        var incomplete = Substitute.For<ITypes>();
                        var marker = typeof(global::Fleet.Fleet.Vessels.StageAvailabilityScope_Gate);
                        incomplete.All.Returns([.. types.All.Where(type => type != marker)]);
                        _incompleteStartup = await Start(incomplete);
                    }

                    [Fact] void should_gate_the_command_by_module_feature_slice_and_itself() => Assert.Equal($"{Module};{Feature};{Slice};{Command}", string.Join(";", _command));
                    [Fact] void should_gate_a_type_added_to_a_gated_namespace() => Assert.Equal($"{Module};{Feature}", string.Join(";", _handAdded));
                    [Fact] void should_gate_a_type_beneath_a_gated_namespace() => Assert.Equal($"{Module};{Feature}", string.Join(";", _beneath));
                    [Fact] void should_not_gate_a_sibling_namespace_that_shares_a_prefix() => Assert.Equal($"{Module}", string.Join(";", _sibling));
                    [Fact] void should_list_the_scopes_of_the_model() => Assert.Equal(
                        $"Fleet.Fleet.Vessels.RegisterVessel: {Slice};Fleet.Fleet.Vessels: {Feature};Fleet.Fleet: {Module}",
                        string.Join(";", _scopes));
                    [Fact] void should_allow_the_command_within_the_module_audience_and_refuse_it_outside() => Assert.Equal(
                        (AvailabilityVerdict.Available, AvailabilityVerdict.Unavailable),
                        (_withModuleAudience, _withoutModuleAudience));
                    [Fact] void should_start_only_when_every_scope_marker_is_discovered()
                    {
                        Assert.Null(_completeStartup);
                        var failure = Assert.IsType<InvalidOperationException>(_incompleteStartup);
                        Assert.Contains("Fleet.Fleet.Vessels.StageAvailabilityScope_Gate", failure.Message, StringComparison.Ordinal);
                    }

                    [Fact] void should_use_the_guest_list_product_id_or_fall_back_to_the_application_name() => Assert.Equal(
                        ("fleet", ProductId), (_defaultProduct, _configuredProduct));

                    [Fact] void should_accept_a_marker_with_the_gate_of_its_namespace() => global::Fleet.GeneratedAvailability.ScopeGateValidation.RequireOwnGate(typeof(global::Fleet.Fleet.Vessels.StageAvailabilityScope_Gate));
                    [Fact] void should_refuse_a_marker_without_a_gate() => Assert.Throws<InvalidOperationException>(() => global::Fleet.GeneratedAvailability.ScopeGateValidation.RequireOwnGate(typeof(global::Fleet.Fleet.VesselsArchive.WithoutGate)));
                    [Fact] void should_refuse_a_marker_with_the_gate_of_another_namespace() => Assert.Throws<InvalidOperationException>(() => global::Fleet.GeneratedAvailability.ScopeGateValidation.RequireOwnGate(typeof(global::Fleet.Fleet.VesselsArchive.WithGateOfAnotherNamespace)));

                    static async Task<ServiceProvider> Build(ITypes types, string tenant, string? product = null) =>
                        (await Configure(types, tenant, product)).Services.BuildServiceProvider();

                    static async Task<HostApplicationBuilder> Configure(ITypes types, string tenant, string? product = null)
                    {
                        var source = new InMemoryAudienceSource();
                        await source.Grant(AudienceLevel.Tenant, "customer", "Customer");
                        foreach (var each in new[] { "customer", "outsider" })
                        {
                            await source.Grant(AudienceLevel.Tenant, each, "Plus");
                            await source.Grant(AudienceLevel.Tenant, each, "Beta");
                        }

                        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
                        builder.Configuration["Showrunner:Product"] = product;
                        builder.Services.AddSingleton<IAudienceSource>(source);
                        // Suspensions are otherwise read from Chronicle, which this host does not run. Nothing is suspended here.
                        builder.Services.AddSingleton<ISuspensionSource, InMemorySuspensionSource>();
                        builder.Services.AddSingleton(types);
                        builder.Services.AddSingleton<IAvailabilitySubjectProvider>(new Tenant(tenant));
                        global::Fleet.GeneratedProvides.Registration.Register(builder.Services);
                        global::Fleet.GeneratedAvailability.Registration.Register(builder);
                        Assert.Single(builder.Services, service => service.ImplementationType == typeof(global::Fleet.GeneratedAvailability.ScopeGateValidation));
                        return builder;
                    }

                    static async Task<AvailabilityVerdict> Decide(ServiceProvider provider, Type part)
                    {
                        await using var scope = provider.CreateAsyncScope();
                        var gate = provider.GetRequiredService<IAvailabilityGate>();
                        return (await gate.Decide(part, scope.ServiceProvider, CancellationToken.None)).Verdict;
                    }

                    static async Task<Exception?> Start(ITypes types)
                    {
                        var builder = await Configure(types, "customer");
                        // The other hosted services need Chronicle, which is not running here.
                        foreach (var other in builder.Services.Where(service => service.ServiceType == typeof(IHostedService) && service.ImplementationType != typeof(global::Fleet.GeneratedAvailability.ScopeGateValidation)).ToArray())
                        {
                            builder.Services.Remove(other);
                        }

                        using var host = builder.Build();
                        return await Record.ExceptionAsync(() => host.StartAsync());
                    }

                    static string[] Describe(IReadOnlyList<AvailabilityExpression> gates) => [.. gates.Select(Describe)];

                    static string Describe(AvailabilityExpression gate) => gate switch
                    {
                        AvailableForAudience audience => $"for {audience.Audience.Value}",
                        AvailableNotAudience audience => $"not {audience.Audience.Value}",
                        AvailableWith block => $"with {block.Name}",
                        AvailabilityAnd all => $"all({string.Join(",", all.Parts.Select(Describe))})",
                        AvailabilityOr any => $"any({string.Join(",", any.Parts.Select(Describe))})",
                        _ => gate.GetType().Name
                    };

                    sealed class Tenant(string tenant) : IAvailabilitySubjectProvider
                    {
                        public AudienceSubject GetSubject() => new(tenant, null);
                    }
                }
                #endif
                """);
            try
            {
                var warnings = await Run("debug-build.log", "build", "Fleet.csproj", "-c", "Debug", "-t:Rebuild", "-warnaserror", "-m:3", "--nologo");
                DebugWarnings = BuildWarnings(warnings);
                await Run("debug-test.log", "test", "Fleet.csproj", "-c", "Debug", "--no-build", "--no-restore", "--nologo", "--logger", "trx;LogFileName=generated.trx", "--results-directory", _evidence.FullName);
                ReleaseWarnings = BuildWarnings(await Run("release-build.log", "build", "Fleet.csproj", "-c", "Release", "-t:Rebuild", "-warnaserror", "-m:3", "--nologo"));
                Results = GeneratedTestResults.Read(XDocument.Load(Path.Combine(_evidence.FullName, "generated.trx")));
            }
            finally
            {
                Cleanup();
            }
        }
    }
}
#endif
