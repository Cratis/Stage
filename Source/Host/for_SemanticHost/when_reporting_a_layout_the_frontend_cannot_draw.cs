// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Scene.Model.Packages;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Semantics;
using Microsoft.AspNetCore.Routing;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost;

/// <summary>
/// The models are the ones the Stage runtime's authored layout spec mounts (Cratis/Stage#1264), so the layout reported here is the
/// one the browser leaves unresolved.
/// </summary>
public class when_reporting_a_layout_the_frontend_cannot_draw : given.a_model_path
{
    [Theory]
    [InlineData("rooted-flow")]
    [InlineData("rooted-unarranged")]
    [InlineData("unrooted-flow")]
    public async Task should_stay_ready_without_naming_a_layout_that_shows_its_screens(string variant) =>
        Assert.Empty(await LayoutRefusals(variant));

    [Theory]
    [InlineData("rooted-flow-without-primary", "unresolved component")]
    [InlineData("rooted-flow-compact-without-primary", "width compact, height compact; width compact, height regular")]
    [InlineData("rootless-web-beside-rooted-phone", "unresolved component")]
    public async Task should_stay_ready_and_name_only_the_layout_the_rendered_profile_hides_screens_in(string variant, string consequence)
    {
        var refusal = Assert.Single(await LayoutRefusals(variant));

        Assert.Equal("Workbench", refusal.GetProperty("artifact").GetString());
        var details = refusal.GetProperty("details").GetString();
        Assert.StartsWith($"{UndrawnLayouts.DiagnosticCode}:", details);
        Assert.Contains(consequence, details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task should_not_name_a_root_layout_no_screen_is_shown_in() =>
        Assert.Empty(await LayoutRefusals("rooted-flow-without-primary", scene => scene with { Screens = [.. scene.Screens.Select(screen => screen with { Layout = "FullPage" })] }));

    [Theory]
    [InlineData("rooted-flow-without-primary", 1)]
    [InlineData("rooted-flow-with-package", 0)]
    public async Task should_name_the_layout_unless_the_rendered_profile_lists_its_approved_package(string variant, int expectedRefusals)
    {
        var package = new ScenePackage("Acme", "1.0.0", PackageKind.ComponentLibrary, [], ["Workbench"], [], [], [], []);

        Assert.Equal(expectedRefusals, (await LayoutRefusals(variant, approvedPackages: [package])).Length);
    }

    static string RepositoryRoot()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Stage.slnx"))) root = Path.GetDirectoryName(root)!;
        return root;
    }

    async Task<JsonElement[]> LayoutRefusals(string variant, Func<SceneApplication, SceneApplication>? shown = null, IEnumerable<ScenePackage>? approvedPackages = null)
    {
        var authored = Path.Combine(RepositoryRoot(), "Source", "Frontend", "Runtime", "src", "fixtures", "authored-layouts", "authored");
        await File.WriteAllTextAsync(_path, await File.ReadAllTextAsync(Path.Combine(authored, $"{variant}.layout.play")) + await File.ReadAllTextAsync(Path.Combine(authored, "Depot.play")));
        var issues = new List<StageUnsupportedIssue>();
        var (loaded, scene) = await SemanticHost.LoadModel(_path, issues);
        Assert.NotNull(loaded);
        Assert.NotNull(scene);
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(Substitute.For<ISemanticRuntime>());
        await using var app = builder.Build();
        var refusals = SemanticHost.DescribeRefusals(loaded, new SemanticRuntimeAdmission(loaded.Plan), shown?.Invoke(scene) ?? scene, approvedPackages);
        SemanticHost.MapStatus(app, () => SemanticHost.RegistrationStatus(SemanticWorld.Empty, issues, app.Services, "Depot", _path), refusals: refusals);

        var endpoint = Assert.Single(((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints));
        await using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = app.Services };
        context.Request.Method = "GET";
        context.Request.Path = "/stage/status";
        context.Response.Body = body;
        await endpoint.RequestDelegate!(context);
        using var document = JsonDocument.Parse(body.ToArray());
        var status = document.RootElement;

        Assert.Equal("ready", status.GetProperty("state").GetString());
        return status.TryGetProperty("refusals", out var all)
            ? [.. all.EnumerateArray().Where(refusal => refusal.GetProperty("kind").GetString() == "layout").Select(refusal => refusal.Clone())]
            : [];
    }
}
