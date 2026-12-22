// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Model.Elements;
using Cratis.Scene.Model.Screens;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cratis.Stage.Host.for_StageSceneRoutes;

public class when_only_a_suffix_sharing_command_route_is_registered : Specification
{
    IReadOnlyDictionary<string, object?> _properties = null!;

    async Task Because()
    {
        var action = new ExternalComponent
        {
            Id = "issue",
            Name = "Issue invoice",
            ComponentName = "core:action",
            Properties = new Dictionary<string, object?> { [SceneSynthesizer.TypeNameProperty] = "Billing.Invoices.Issue" },
            Slots = new Dictionary<string, IReadOnlyList<SceneElement>>()
        };
        var screen = new Screen("Invoices", "AppShell", new Dictionary<string, IReadOnlyList<SceneElement>> { ["content"] = [action] }, [], [], null);
        await using var app = WebApplication.CreateBuilder().Build();
        app.MapPost("/api/other-billing-issue", () => Results.Ok()).WithName("ExecuteOther.Billing.Invoices.Issue");
        IEndpointRouteBuilder routes = app;
        var endpoints = new CompositeEndpointDataSource(routes.DataSources);

        var routed = StageSceneRoutes.WithRoutes(new SceneApplication([], [], [], [], [], [screen]), endpoints, NullLogger.Instance);
        _properties = routed.Screens.Single().SlotContent["content"].OfType<ExternalComponent>().Single().Properties;
    }

    [Fact] void should_not_attach_a_route() => _properties.ContainsKey(SceneSynthesizer.RouteProperty).ShouldBeFalse();
    [Fact] void should_mark_the_command_route_as_unresolved() => _properties[StageSceneRoutes.RouteStatusProperty].ShouldEqual("unresolved");
}
