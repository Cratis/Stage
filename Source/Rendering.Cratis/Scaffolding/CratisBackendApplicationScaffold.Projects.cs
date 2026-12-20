// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis.Scaffolding;

public sealed partial class CratisBackendApplicationScaffold
{
    // All specification renderers emit slice-local when_*.cs files, including query/projection companions.
    // Hand-written specifications follow the same convention in when_*, for_* and given folders.
    const string SpecificationGlobs = "**/when_*.cs;**/when_*/**;**/for_*/**;**/given/**";

    internal static string DirectoryBuildProps(CratisBackendApplicationScaffoldProfile profile) =>
        $$"""
        <Project>
          <PropertyGroup>
            <TargetFramework>{{profile.TargetFramework}}</TargetFramework>
            <LangVersion>latest</LangVersion>
            <Nullable>enable</Nullable>
            <ImplicitUsings>enable</ImplicitUsings>
            <CratisReadProtection>On</CratisReadProtection>
            <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
            <!-- Source mapping and audit availability/advisories depend on the restore environment; keep them visible as warnings. -->
            <WarningsNotAsErrors>$(WarningsNotAsErrors);NU1507;NU1900;NU1901;NU1902;NU1903;NU1904</WarningsNotAsErrors>
            <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
            <!-- Use this application's analyzer rules, not configuration discovered in ancestor repositories. -->
            <DiscoverEditorConfigFiles>false</DiscoverEditorConfigFiles>
            <DiscoverGlobalAnalyzerConfigFiles>false</DiscoverGlobalAnalyzerConfigFiles>
            <!-- The source .play model is authoritative, so reverse code-to-model extraction is redundant. -->
            <CratisEmbeddedScreenplayEnabled>false</CratisEmbeddedScreenplayEnabled>
          </PropertyGroup>
          <ItemGroup>
            <EditorConfigFiles Include="$(MSBuildThisFileDirectory).editorconfig" />
          </ItemGroup>
        </Project>
        """;

    internal static string DirectoryBuildTargets() => "<Project />";

    internal static string DirectoryPackagesProps(CratisBackendApplicationScaffoldProfile profile) =>
        $$"""
        <Project>
          <PropertyGroup>
            <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
            <CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>
          </PropertyGroup>
          <ItemGroup>
            <PackageVersion Include="Cratis.Screenplay" Version="{{ScaffoldPackageVersions.Screenplay}}" />
            <PackageVersion Include="Cratis.Screenplay.Matching" Version="{{ScaffoldPackageVersions.ScreenplayMatching}}" />
            <PackageVersion Include="Cratis" Version="{{profile.CratisPackageVersion}}" />
            <PackageVersion Include="Cratis.Arc.Chronicle.Testing" Version="{{profile.CratisArcChronicleTestingPackageVersion}}" />
            <PackageVersion Include="Microsoft.Orleans.Streaming" Version="{{ScaffoldPackageVersions.OrleansStreaming}}" />
            <PackageVersion Include="Cratis.Arc.MongoDB" Version="{{profile.CratisArcMongoDBPackageVersion}}" />
            <PackageVersion Include="Cratis.Chronicle" Version="{{profile.CratisChroniclePackageVersion}}" />
            <PackageVersion Include="Cratis.Chronicle.AspNetCore" Version="{{profile.CratisChroniclePackageVersion}}" />
            <PackageVersion Include="Cratis.Chronicle.Testing" Version="{{profile.CratisChroniclePackageVersion}}" />
            <PackageVersion Include="Cratis.Choreography" Version="{{ScaffoldPackageVersions.Choreography}}" />
            <PackageVersion Include="Cratis.Choreography.Chronicle" Version="{{ScaffoldPackageVersions.ChoreographyChronicle}}" />
            <PackageVersion Include="Cratis.Specifications" Version="{{profile.CratisSpecificationsPackageVersion}}" />
            <PackageVersion Include="Cratis.Specifications.XUnit" Version="{{profile.CratisSpecificationsXUnitPackageVersion}}" />
            <PackageVersion Include="Microsoft.Extensions.Telemetry.Abstractions" Version="{{ScaffoldTelemetryVersions.ForTargetFramework(profile.TargetFramework)}}" />
            <PackageVersion Include="Microsoft.Identity.Web" Version="{{ScaffoldPackageVersions.IdentityWeb}}" />
            <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="{{profile.MicrosoftNetTestSdkPackageVersion}}" />
            <PackageVersion Include="NSubstitute" Version="{{profile.NSubstitutePackageVersion}}" />
            <!-- Pkcs is pinned transitively for Microsoft.Identity.Web.TokenCache; referenced by no project.
                 System.Security.Cryptography.Xml is part of the ASP.NET Core shared framework, so it is pruned
                 and serviced by the ASP.NET Core 10.0.x runtime. -->
            <PackageVersion Include="System.Security.Cryptography.Pkcs" Version="{{ScaffoldPackageVersions.CryptographyPkcs}}" />
            <!-- GHSA-jhxf-6qff-p2jg: transitive Microsoft.Bcl.Cryptography below 10.0.16 fails restore with NU1903. -->
            <PackageVersion Include="Microsoft.Bcl.Cryptography" Version="{{ScaffoldPackageVersions.BclCryptography}}" />
            <PackageVersion Include="System.Diagnostics.DiagnosticSource" Version="{{ScaffoldPackageVersions.DiagnosticSource}}" />
            <PackageVersion Include="Cratis.Arc.ProxyGenerator.Build" Version="{{ScaffoldPackageVersions.ProxyGenerator}}" />
            <PackageVersion Include="xunit" Version="{{profile.XunitPackageVersion}}" />
            <PackageVersion Include="xunit.runner.visualstudio" Version="{{profile.XunitRunnerVisualStudioPackageVersion}}" />
          </ItemGroup>
        </Project>
        """;

    static string Solution(CratisBackendApplicationScaffoldRequest request) =>
        $$"""
        <Solution>
          <Project Path="{{request.ProjectName}}.csproj" />
        </Solution>
        """;

    // Specifications live beside the slices they specify and compile into the application in Debug only, so
    // "dotnet test" runs them from the application project and a Release build needs no test packages.
    static string Project(CratisBackendApplicationScaffoldRequest request) =>
        $$"""
        <Project Sdk="Microsoft.NET.Sdk.Web">
          <PropertyGroup>
            <RootNamespace>{{request.RootNamespace}}</RootNamespace>
            <IsPackable>false</IsPackable>
            <CratisProxiesOutputPath>$(MSBuildThisFileDirectory)</CratisProxiesOutputPath>
            <CratisProxiesSegmentsToSkip>1</CratisProxiesSegmentsToSkip>
            <CratisProxiesSkipOutputDeletion>true</CratisProxiesSkipOutputDeletion>
            <CratisProxiesSkipCommandNameInRoute>true</CratisProxiesSkipCommandNameInRoute>
            <CratisProxiesUseSourceFileAsOutputFile>true</CratisProxiesUseSourceFileAsOutputFile>
            <!-- The proxy generator loads the application's assemblies on the runtime it runs on. Chronicle 19.187 and later
                 reference System.Diagnostics.DiagnosticSource 11 from their net10.0 build too, which a net10.0 runtime does not carry. -->
            <CratisProxyGeneratorEnvironmentVariables>DOTNET_ROLL_FORWARD=LatestMajor</CratisProxyGeneratorEnvironmentVariables>
            <!-- Program.cs is the entry point; the test SDK must not generate another one. This holds in every
                 configuration: a restore for Debug writes the test SDK's targets into the restore assets, which a
                 later Release build without a restore still imports. -->
            <GenerateProgramFile>false</GenerateProgramFile>
          </PropertyGroup>
          <PropertyGroup Condition="'$(Configuration)' == 'Debug'">
            <IsTestProject>true</IsTestProject>
            <!-- Stage reads specification outcomes by their fully qualified test names, so the runner must keep them
                 rather than the readable display names. -->
            <CratisSpecificationsReadableNames>false</CratisSpecificationsReadableNames>
          </PropertyGroup>
          <ItemGroup>
            <Content Remove="package.json" />
            <None Remove="package.json" />
            <!-- The localization catalogs are compiled into the frontend; the Web SDK would otherwise copy every JSON file to the output. -->
            <StageLocalizationCatalog Include="**/messages.en.json;locales/**;localization.json"
                                      Exclude="wwwroot/**;bin/**;obj/**;node_modules/**;**/.*/**" />
            <Content Remove="@(StageLocalizationCatalog)" />
            <None Remove="@(StageLocalizationCatalog)" />
          </ItemGroup>
          <ItemGroup Condition="'$(Configuration)' != 'Debug'">
            <Compile Remove="{{SpecificationGlobs}}" />
          </ItemGroup>
          <ItemGroup>
            <PackageReference Include="Cratis.Screenplay.Matching" />
            <PackageReference Include="Cratis" />
            <PackageReference Include="Cratis.Arc.MongoDB" />
            <!-- The proxy generator is held below the Arc release: from 24.8 a proxy imports PartIdentity from the Arc frontend reflection
                 module, which the Arc 22 frontend packages this scaffold is frozen with do not export (Cratis/Stage#1135). The reference is a deliberate downgrade of the generator alone. -->
            <PackageReference Include="Cratis.Arc.ProxyGenerator.Build" NoWarn="NU1605" />
            <PackageReference Include="Cratis.Chronicle" />
            <PackageReference Include="Cratis.Chronicle.AspNetCore" />
            <PackageReference Include="Cratis.Choreography" />
            <PackageReference Include="Cratis.Choreography.Chronicle" />
            <PackageReference Include="Microsoft.Identity.Web" />
          </ItemGroup>
          <ItemGroup Condition="'$(Configuration)' == 'Debug'">
            <PackageReference Include="Cratis.Arc.Chronicle.Testing" />
            <PackageReference Include="Microsoft.Orleans.Streaming" />
            <PackageReference Include="Cratis.Chronicle.Testing" />
            <PackageReference Include="Cratis.Specifications" />
            <PackageReference Include="Cratis.Specifications.XUnit" />
            <PackageReference Include="Microsoft.Extensions.Telemetry.Abstractions" />
            <PackageReference Include="Microsoft.NET.Test.Sdk" />
            <PackageReference Include="NSubstitute" />
            <PackageReference Include="xunit" />
            <PackageReference Include="xunit.runner.visualstudio">
              <PrivateAssets>all</PrivateAssets>
              <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
            </PackageReference>
          </ItemGroup>
          <Import Project="GeneratedAvailability/Availability.props" Condition="Exists('GeneratedAvailability/Availability.props')" />
          <Import Project="Customizations/Dependencies.props" Condition="Exists('Customizations/Dependencies.props')" />
        </Project>
        """;
}
