// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisFrontendApplicationScaffold.given;
using Cratis.Stage.Rendering.Cratis.Scaffolding;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisFrontendApplicationScaffold;

public class when_creating_the_current_frontend_scaffold : a_current_frontend_scaffold
{
    static readonly string[] _expectedShellPaths =
    [
        ".frontend/index.css",
        ".frontend/index.html",
        ".frontend/main.tsx",
        ".frontend/tsconfig.json",
        ".frontend/tsconfig.node.json",
        ".frontend/vite-env.d.ts",
        ".frontend/vite.config.ts",
        ".gitignore",
        ".yarnrc.yml",
        "package.json",
        "tsconfig.json"
    ];

    [Fact] void should_create_the_exact_shell_roster() => _first.Select(PathOf).SequenceEqual(_expectedShellPaths).ShouldBeTrue();
    [Fact] void should_not_copy_the_stage_runtime_beside_the_shell() => _first.Select(PathOf).Count(IsRuntime).ShouldEqual(0);
    [Fact] void should_create_the_roster_in_ordinal_order() => _first.Select(PathOf).SequenceEqual(_first.Select(PathOf).Order(StringComparer.Ordinal)).ShouldBeTrue();
    [Fact] void should_version_every_input_with_the_scaffold_contract() => _first.All(input => input.Version == "4").ShouldBeTrue();
    [Fact] void should_repeat_the_same_input_names() => _second.Select(input => input.Name).SequenceEqual(_first.Select(input => input.Name)).ShouldBeTrue();
    [Fact] void should_repeat_the_same_input_hashes() => _second.Select(input => input.Sha256).SequenceEqual(_first.Select(input => input.Sha256)).ShouldBeTrue();
    [Fact] void should_repeat_the_same_input_bytes() => _second.Zip(_first).All(pair => pair.First.Bytes.SequenceEqual(pair.Second.Bytes)).ShouldBeTrue();
    [Fact] void should_encode_every_input_as_strict_utf8_without_a_byte_order_mark() => _first.All(IsUtf8WithoutByteOrderMark).ShouldBeTrue();
    [Fact] void should_normalize_every_input_to_line_feeds() => _first.All(input => !input.Bytes.Contains((byte)'\r')).ShouldBeTrue();
    [Fact] void should_end_every_input_with_exactly_one_line_feed_byte() => _first.All(EndsWithExactlyOneLineFeed).ShouldBeTrue();
    [Fact] void should_reject_a_missing_request_with_the_project_exception() => Catch.Exception(() => new CratisFrontendApplicationScaffold().Create(null!)).ShouldBeOfExactType<InvalidCratisBackendApplicationScaffold>();
    [Fact] void should_pin_every_dependency_exactly() => DependencyVersions().ShouldEqual(ExpectedDependencyVersions());

    // The npm Arc packages are on the Arc 25 line (see when_pinning_the_current_frontend_package_set).
    [Fact] void should_pin_emitted_npm_arc_to_the_arc_25_line() => PackageJson().RootElement.GetProperty("dependencies").GetProperty("@cratis/arc").GetString().ShouldEqual("25.36.0");

    /// <summary>
    /// The shell declares what a composed screen imports.
    /// </summary>
    /// <remarks>
    /// A planned scene payload and its binding module import the component library and the Scene packages, so a
    /// shell that omitted them would emit an application whose own generated code cannot resolve its imports.
    /// </remarks>
    [Fact] void should_reference_the_component_stack() => _first.Any(input => Text(input).Contains("@cratis/components", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_reference_the_scene_packages() => _first.Any(input => Text(input).Contains("@cratis/scene.components", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_not_reference_the_retired_styled_adapter_file() => new[] { ".frontend/tsconfig.json", ".frontend/tsconfig.node.json" }.Select(Content).All(text => !text.Contains("styledPrimeReact.ts", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_mount_the_arc_provider_with_the_application_locale() => Content(".frontend/main.tsx").ShouldContain("<Arc locale={locale}>");
    [Fact] void should_create_the_locale_from_the_language_policy_and_the_generated_loaders() => Content(".frontend/main.tsx").ShouldContain("createStageLocale(policies['../localization.json'], loaders['../generated/localization-loaders.ts'])");
    [Fact] void should_load_the_catalogs_before_rendering() => Content(".frontend/main.tsx").IndexOf("await locale?.ready;", StringComparison.Ordinal).ShouldBeLessThan(Content(".frontend/main.tsx").IndexOf("ReactDOM.createRoot", StringComparison.Ordinal));
    [Fact] void should_not_build_strings_into_the_empty_stage() => Content(".frontend/main.tsx").ShouldNotContain("strings:");
    [Fact] void should_generate_catalog_loaders_at_the_project_root() => Content(".frontend/vite.config.ts").ShouldContain("localization({ root: '..' })");
    [Fact] void should_only_localize_an_application_with_a_language_policy() => Content(".frontend/vite.config.ts").ShouldContain("existsSync(fileURLToPath(new URL('../localization.json', import.meta.url)))");
    [Fact] void should_type_check_the_catalogs_the_generated_loaders_import() => Content(".frontend/tsconfig.json").ShouldContain("\"resolveJsonModule\": true");
    [Fact] void should_keep_the_native_query_hub_transport() => Content(".frontend/main.tsx").ShouldNotContain("queryDirectMode");
    [Fact] void should_import_published_tokens_before_styles_and_local_overrides() => Content(".frontend/index.css").StartsWith("@import '@cratis/components/tokens';\n@import '@cratis/components/styles';\n", StringComparison.Ordinal).ShouldBeTrue();
    [Fact] void should_not_apply_a_product_theme_implicitly() => Content(".frontend/index.css").ShouldNotContain("@cratis/components/theme");
    [Fact] void should_discover_optional_unmanaged_styles_before_rendering() => Content(".frontend/main.tsx").ShouldContain("import.meta.glob('../Customizations/styles.css');");
    [Fact] void should_wait_for_the_optional_unmanaged_styles() => Content(".frontend/main.tsx").ShouldContain("await Object.values(customStyles)[0]?.();");
    [Fact] void should_discover_the_unmanaged_behavior_hook() => Content(".frontend/main.tsx").ShouldContain("await loadStageCustomizations(import.meta.glob('../Customizations/index.{ts,tsx}'))");
    [Fact] void should_apply_unmanaged_components_and_navigation() => Content(".frontend/main.tsx").ShouldContain("...customizations.components }} isVisible={customizations.isVisible}");
    [Fact] void should_leave_customizations_unmanaged() => _first.Any(input => PathOf(input).StartsWith("Customizations/", StringComparison.OrdinalIgnoreCase)).ShouldBeFalse();
    [Fact] void should_await_unmanaged_styles_before_rendering() => Content(".frontend/main.tsx").IndexOf("await Object.values(customStyles)[0]?.();", StringComparison.Ordinal).ShouldBeLessThan(Content(".frontend/main.tsx").IndexOf("ReactDOM.createRoot", StringComparison.Ordinal));

    /// <summary>
    /// The composed screen renders through the component library, which the maintained reference application
    /// mounts a provider for. Rendering its components without it is how a generated application would build
    /// cleanly and then fail in a browser.
    /// </summary>
    [Fact] void should_mount_the_components_provider() => Content(".frontend/main.tsx").ShouldContain("<CratisComponentsProvider>");

    [Fact] void should_render_the_composed_screen_through_the_stage_runtime() => Content(".frontend/main.tsx").ShouldContain("} from '@cratis/stage.runtime';");
    [Fact] void should_read_the_content_the_planner_emitted() => Content(".frontend/main.tsx").ShouldContain("import.meta.glob<StageStaticContent>('../src/stage.ts', { eager: true, import: 'stage' })");
    [Fact] void should_serve_the_runtime_from_the_built_in_content() => Content(".frontend/main.tsx").ShouldContain("const source = staticStageSource(stage);");
    [Fact] void should_resolve_components_through_the_cratis_package_registry() => Content(".frontend/main.tsx").ShouldContain("<App components={{ ...cratisComponentsRuntimePackage.components, ...customizations.components }} isVisible={customizations.isVisible} />");
    [Fact] void should_load_the_runtime_only_components_entry() => Content(".frontend/main.tsx").ShouldContain("import { cratisComponentsRuntimePackage } from '@cratis/scene.components/runtime';");
    [Fact] void should_not_load_the_design_time_components_package() => Content(".frontend/main.tsx").ShouldNotContain("import { cratisComponentsPackage }");
    [Fact] void should_not_mount_a_prime_provider_by_default() => Content(".frontend/main.tsx").ShouldNotContain("PrimeReactProvider");
    [Fact] void should_not_install_the_prime_styling_plugin_by_default() => Content(".frontend/vite.config.ts").ShouldNotContain("styledPrimeReact");
    [Fact] void should_load_the_metadata_reflection_polyfill_first() => Content(".frontend/main.tsx").Split('\n')[0].ShouldEqual("import 'reflect-metadata';");
    [Fact] void should_build_into_the_hosted_web_root() => Content(".frontend/vite.config.ts").ShouldContain("outDir: '../wwwroot'");
    [Fact] void should_emit_arc_metadata_for_the_frontend() => Content(".frontend/vite.config.ts").ShouldContain("EmitMetadataPlugin");
    [Fact] void should_proxy_every_backend_surface_while_developing() => ProxiedPaths().ShouldEqual("/.cratis|/api|/swagger");
    [Fact] void should_name_the_package_after_the_application() => PackageProperty("name").ShouldEqual("myapp");
    [Fact] void should_keep_the_package_private() => PackageJson().RootElement.GetProperty("private").GetBoolean().ShouldBeTrue();
    [Fact] void should_resolve_fundamentals_to_the_pinned_version_so_arc_does_not_nest_a_second_copy() => PackageJson().RootElement.GetProperty("resolutions").GetProperty("@cratis/fundamentals").GetString().ShouldEqual(CratisFrontendPackageSet.Current.FundamentalsPackageVersion);
    [Fact] void should_pin_modern_yarn_for_typescript_seven() => PackageProperty("packageManager").ShouldEqual("yarn@4.18.1");
    [Fact] void should_install_node_modules_for_the_typescript_and_vite_toolchain() => Content(".yarnrc.yml").ShouldContain("nodeLinker: node-modules\n");
    [Fact] void should_preapprove_only_cratis_packages_for_release_day_installs() => Content(".yarnrc.yml").ShouldEqual("nodeLinker: node-modules\nnpmPreapprovedPackages:\n  - \"@cratis/*\"\n");
    [Fact] void should_run_vite_through_the_frontend_configuration() => PackageScript("dev").ShouldEqual("vite --config .frontend/vite.config.ts");
    [Fact] void should_type_check_before_bundling() => PackageScript("build").ShouldEqual("tsc -b .frontend/tsconfig.json && vite build --config .frontend/vite.config.ts");
    [Fact] void should_extend_the_frontend_type_configuration_from_the_root() => Content("tsconfig.json").ShouldContain("\"extends\": \"./.frontend/tsconfig.json\"");
    [Fact] void should_type_check_the_bundler_configuration_through_the_referenced_project() => Content(".frontend/tsconfig.json").ShouldContain("\"path\": \"./tsconfig.node.json\"");
    [Fact] void should_type_the_react_shell_it_compiles() => DependencyVersions().ShouldContain("@types/react=");
    [Fact] void should_ignore_the_bundled_web_root_and_node_modules() => Content(".gitignore").ShouldContain("wwwroot/");
    [Fact] void should_ignore_yarn_install_state() => Content(".gitignore").ShouldContain("\n.yarn/\n");
    [Fact] void should_not_emit_wildcard_range_or_latest_versions() => HasForbiddenValues().ShouldBeFalse();

    static bool IsRuntime(string path) => path.StartsWith(".frontend/stage/", StringComparison.Ordinal) || path == ".frontend/styledPrimeReact.ts";

    JsonDocument PackageJson() => JsonDocument.Parse(Content("package.json"));

    string PackageProperty(string name) => PackageJson().RootElement.GetProperty(name).GetString()!;

    [Fact]
    void should_align_every_scene_peer_with_both_frontend_manifests()
    {
        using var frontend = FrontendManifest("package.json");
        using var runtime = FrontendManifest(Path.Combine("Runtime", "package.json"));
        var dependencies = ScenePackages(frontend.RootElement.GetProperty("dependencies"));
        var peers = ScenePackages(runtime.RootElement.GetProperty("peerDependencies"));
        var expected = new[] { "@cratis/scene.blueprint.default", "@cratis/scene.components", "@cratis/scene.engine", "@cratis/scene.extensions", "@cratis/scene.model", "@cratis/scene.primereact", "@cratis/scene.react" };
        dependencies.Keys.Order(StringComparer.Ordinal).ShouldEqual(expected);
        peers.Keys.Order(StringComparer.Ordinal).ShouldEqual(expected);
        foreach (var name in expected)
        {
            peers[name].ShouldEqual(CratisFrontendPackageSet.Current.ScenePackageVersion);
            dependencies[name].ShouldEqual(peers[name]);
        }
    }

    [Fact]
    void should_omit_only_the_optional_scene_peer_from_the_default_scaffold()
    {
        using var runtime = FrontendManifest(Path.Combine("Runtime", "package.json"));
        var peers = ScenePackages(runtime.RootElement.GetProperty("peerDependencies"));
        var metadata = runtime.RootElement.GetProperty("peerDependenciesMeta").EnumerateObject()
            .Where(peer => peer.Name.StartsWith("@cratis/scene.", StringComparison.Ordinal)).ToArray();
        metadata.Select(peer => peer.Name).ShouldEqual(["@cratis/scene.primereact"]);
        metadata.Single().Value.GetProperty("optional").GetBoolean().ShouldBeTrue();
        using var generated = PackageJson();
        var packages = ScenePackages(generated.RootElement.GetProperty("dependencies"));
        packages.Keys.Order(StringComparer.Ordinal).ShouldEqual(peers.Keys.Except(metadata.Select(peer => peer.Name)).Order(StringComparer.Ordinal));
        foreach (var peer in packages) peer.Value.ShouldEqual(peers[peer.Key]);
    }

    static Dictionary<string, string> ScenePackages(JsonElement section) => section.EnumerateObject()
        .Where(package => package.Name.StartsWith("@cratis/scene.", StringComparison.Ordinal))
        .ToDictionary(package => package.Name, package => package.Value.GetString()!, StringComparer.Ordinal);

    static JsonDocument FrontendManifest(string relativePath, [CallerFilePath] string specification = "") =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(specification)!, "..", "..", "Frontend", relativePath)));

    string PackageScript(string name) => PackageJson().RootElement.GetProperty("scripts").GetProperty(name).GetString()!;

    string DependencyVersions()
    {
        using var document = PackageJson();
        var dependencies = document.RootElement.GetProperty("dependencies").EnumerateObject()
            .Concat(document.RootElement.GetProperty("devDependencies").EnumerateObject())
            .Select(property => $"{property.Name}={property.Value.GetString()}")
            .Order(StringComparer.Ordinal);
        return string.Join('|', dependencies);
    }

    static string ExpectedDependencyVersions() => string.Join(
        '|',
        new[]
        {
            $"@cratis/arc={CratisFrontendPackageSet.Current.ArcPackageVersion}",
            $"@cratis/arc.react={CratisFrontendPackageSet.Current.ArcReactPackageVersion}",
            $"@cratis/arc.vite={CratisFrontendPackageSet.Current.ArcVitePackageVersion}",
            $"@cratis/components={CratisFrontendPackageSet.Current.ComponentsPackageVersion}",
            $"@cratis/fundamentals={CratisFrontendPackageSet.Current.FundamentalsPackageVersion}",
            $"@cratis/scene.blueprint.default={CratisFrontendPackageSet.Current.ScenePackageVersion}",
            $"@cratis/scene.components={CratisFrontendPackageSet.Current.ScenePackageVersion}",
            $"@cratis/scene.engine={CratisFrontendPackageSet.Current.ScenePackageVersion}",
            $"@cratis/scene.extensions={CratisFrontendPackageSet.Current.ScenePackageVersion}",
            $"@cratis/scene.model={CratisFrontendPackageSet.Current.ScenePackageVersion}",
            $"@cratis/scene.react={CratisFrontendPackageSet.Current.ScenePackageVersion}",
            $"@cratis/showrunner.notes={CratisFrontendPackageSet.Current.ShowrunnerNotesPackageVersion}",
            $"@cratis/showrunner.notes.react={CratisFrontendPackageSet.Current.ShowrunnerNotesPackageVersion}",
            $"@cratis/stage.runtime={ScaffoldPackageVersions.StageRuntime}",
            "@types/node=26.6.6",
            "@types/react=19.3.0",
            "@types/react-dom=19.3.0",
            "@vitejs/plugin-react=6.2.1",
            "lucide-react=1.68.0",
            "react=19.3.1",
            "react-dom=19.3.1",
            "react-router-dom=7.18.5",
            "reflect-metadata=0.2.2",
            "rxjs=7.8.2",
            "tsyringe=4.10.0",
            "typescript=7.0.2",
            "vite=8.3.5"
        }.Order(StringComparer.Ordinal));

    string ProxiedPaths() => string.Join(
        '|',
        Content(".frontend/vite.config.ts").Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("'/", StringComparison.Ordinal))
            .Select(line => line[1..line.IndexOf('\'', 1)]));

    bool HasForbiddenValues()
    {
        using var document = PackageJson();
        var versions = document.RootElement.GetProperty("dependencies").EnumerateObject()
            .Concat(document.RootElement.GetProperty("devDependencies").EnumerateObject())
            .Select(property => property.Value.GetString());
        return versions.Any(version =>
            version.Contains('*', StringComparison.Ordinal) ||
            version.Contains('^', StringComparison.Ordinal) ||
            version.Contains('~', StringComparison.Ordinal) ||
            version.Contains('-', StringComparison.Ordinal) ||
            version.Contains("latest", StringComparison.OrdinalIgnoreCase));
    }

    static bool IsUtf8WithoutByteOrderMark(ArtifactRenderInput input)
    {
        _ = Text(input);
        return input.Bytes.Length < 3 || input.Bytes[0] != 0xef || input.Bytes[1] != 0xbb || input.Bytes[2] != 0xbf;
    }

    static bool EndsWithExactlyOneLineFeed(ArtifactRenderInput input) =>
        input.Bytes.Length > 1 && input.Bytes[^1] == (byte)'\n' && input.Bytes[^2] != (byte)'\n';
}
