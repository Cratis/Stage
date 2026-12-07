// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Semantics;
using Microsoft.AspNetCore.Routing;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost;

public class when_reporting_non_blocking_refusals : given.a_model_path
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task should_report_a_ready_model_with_only_its_non_blocking_refusals(bool hasDescribedHandler)
    {
        var handler = hasDescribedHandler ? "        handler\n          implementation\n            hint \"Register a project\"\n" : string.Empty;
        await File.WriteAllTextAsync(_path, $"""
            module Projects
              feature Registration
                slice StateChange RegisterProject
                  command RegisterProject
                    projectId Uuid identifier
            {handler}        produces ProjectRegistered
                      for projectId
                  event ProjectRegistered
            """);
        var issues = new List<StageUnsupportedIssue>();
        var (loaded, _) = await SemanticHost.LoadModel(_path, issues);
        Assert.NotNull(loaded);
        var admission = new SemanticRuntimeAdmission(loaded.Plan);
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(Substitute.For<ISemanticRuntime>());
        await using var app = builder.Build();
        SemanticHost.MapStatus(app, () => SemanticHost.RegistrationStatus(SemanticWorld.Empty, issues, app.Services, "Projects", _path), refusals: SemanticHost.DescribeRefusals(loaded, admission));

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
        Assert.False(status.TryGetProperty("issues", out _));
        Assert.Equal(hasDescribedHandler, status.TryGetProperty("refusals", out var refusals));
        if (hasDescribedHandler)
        {
            var refusal = Assert.Single(refusals.EnumerateArray());
            Assert.Equal("command", refusal.GetProperty("kind").GetString());
            Assert.Equal(loaded.Plan.Commands.Values.Single().Id.ToString(), refusal.GetProperty("artifact").GetString());
            Assert.Equal("RegisterProject", refusal.GetProperty("name").GetString());
            Assert.Equal("ImplementationBody", refusal.GetProperty("capability").GetString());
            Assert.StartsWith("STAGE-IMPL-002:", refusal.GetProperty("details").GetString());
        }
    }
}
