// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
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
    [InlineData("rooted-flow", false)]
    [InlineData("rooted-unarranged", false)]
    [InlineData("unrooted-flow", false)]
    [InlineData("rooted-flow-without-primary", true)]
    public async Task should_stay_ready_and_name_only_a_layout_that_hides_its_screens(string variant, bool isRefused)
    {
        var authored = Path.Combine(RepositoryRoot(), "Source", "Frontend", "Runtime", "src", "fixtures", "authored-layouts", "authored");
        await File.WriteAllTextAsync(_path, await File.ReadAllTextAsync(Path.Combine(authored, $"{variant}.layout.play")) + await File.ReadAllTextAsync(Path.Combine(authored, "Depot.play")));
        var issues = new List<StageUnsupportedIssue>();
        var (loaded, scene) = await SemanticHost.LoadModel(_path, issues);
        Assert.NotNull(loaded);
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(Substitute.For<ISemanticRuntime>());
        await using var app = builder.Build();
        SemanticHost.MapStatus(app, () => SemanticHost.RegistrationStatus(SemanticWorld.Empty, issues, app.Services, "Depot", _path), refusals: SemanticHost.DescribeRefusals(loaded, new SemanticRuntimeAdmission(loaded.Plan), scene));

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
        var layouts = status.TryGetProperty("refusals", out var refusals)
            ? refusals.EnumerateArray().Where(refusal => refusal.GetProperty("kind").GetString() == "layout").ToArray()
            : [];
        Assert.Equal(isRefused ? 1 : 0, layouts.Length);
        if (isRefused)
        {
            Assert.Equal("Workbench", layouts[0].GetProperty("artifact").GetString());
            Assert.StartsWith($"{UndrawnLayouts.DiagnosticCode}:", layouts[0].GetProperty("details").GetString());
        }
    }

    static string RepositoryRoot()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Stage.slnx"))) root = Path.GetDirectoryName(root)!;
        return root;
    }
}
