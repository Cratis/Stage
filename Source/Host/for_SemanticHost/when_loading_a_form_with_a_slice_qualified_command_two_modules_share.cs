// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Scene.Model;
using Cratis.Scene.Model.Elements;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost;

public class when_loading_a_form_with_a_slice_qualified_command_two_modules_share : given.a_model_path
{
    // The desk is declared in Shipping, where the bare name Issue means Shipping's command. A form placed on it names Billing's
    // Issue by its trailing slice path, which must reach Billing's command, not Shipping's and not no command at all.
    const string Source = """
        module Billing
          feature Invoicing
            slice StateChange IssueInvoice
              command Issue
                invoiceId Uuid identifier
                customer Uuid
                produces InvoiceIssued
                  for invoiceId
                  customer = customer
              event InvoiceIssued
                customer Uuid
        module Shipping
          feature Dispatching
            screen Desk
              title "Desk"
              action Issue for screen
            slice StateChange IssueLabel
              command Issue
                labelId Uuid identifier
                parcelCount Int
                produces LabelIssued
                  for labelId
                  parcelCount = parcelCount
              event LabelIssued
                parcelCount Int
              uses screen Desk
        """;

    const string BillingRoute = "/api/billing/invoicing/issue-invoice";
    const string ShippingRoute = "/api/shipping/dispatching/issue-label";

    JsonObject _action = null!;
    JsonObject _form = null!;

    async Task Because()
    {
        await File.WriteAllTextAsync(_path, given.SceneModelSource.ForEngine("semantic") + "\n" + Source);
        var (model, scene) = await SemanticHost.LoadModel(_path, []);
        Assert.True(model is not null && scene is not null);

        var desk = scene.Screens.Single(screen => screen.Name.Contains("Desk", StringComparison.Ordinal));
        var slots = new Dictionary<string, IReadOnlyList<SceneElement>>(desk.SlotContent, StringComparer.Ordinal)
        {
            ["form"] = [new ExternalComponent
            {
                Id = "issue-form",
                Name = "Issue",
                ComponentName = "Stage:commandForm",
                Properties = new Dictionary<string, object?> { ["command"] = "IssueInvoice.Issue" },
                Slots = new Dictionary<string, IReadOnlyList<SceneElement>>()
            }]
        };
        var enriched = SceneSynthesizer.Synthesize(scene with { Screens = [desk with { SlotContent = slots }] }, model.Model);
        await using var app = WebApplication.CreateBuilder().Build();
        app.MapPost(BillingRoute, () => Results.Ok()).WithName("ExecuteStage.Billing.Invoicing.IssueInvoice.Issue");
        app.MapPost(ShippingRoute, () => Results.Ok()).WithName("ExecuteStage.Shipping.Dispatching.IssueLabel.Issue");
        var endpoints = new CompositeEndpointDataSource(((IEndpointRouteBuilder)app).DataSources);
        var routed = StageSceneRoutes.WithRoutes(enriched, endpoints, NullLogger.Instance);
        var screen = JsonSerializer.SerializeToNode(routed.Screens.Single(), SceneJson.Options)!;
        _action = Properties(screen, "core:action");
        _form = Properties(screen, "Stage:commandForm");
    }

    [Fact] void should_give_the_form_the_qualified_commands_metadata() => _form["metadataStatus"]?.GetValue<string>().ShouldEqual("available");

    [Fact]
    void should_give_the_form_the_qualified_commands_schema() =>
        JsonNode.Parse(_form[SceneSynthesizer.SchemaProperty]!.GetValue<string>())!["properties"]!["invoiceId"].ShouldNotBeNull();

    [Fact]
    void should_route_the_form_to_the_qualified_command_and_the_action_to_the_screens_own() =>
        (_form["route"]?.GetValue<string>(), _action["route"]?.GetValue<string>()).ShouldEqual((BillingRoute, ShippingRoute));

    static JsonObject Properties(JsonNode screen, string component) => Elements(screen, component).Single()["properties"]!.AsObject();

    static IEnumerable<JsonObject> Elements(JsonNode? node, string component) => node switch
    {
        JsonObject element when element["componentName"]?.GetValue<string>() == component => [element],
        JsonObject element => element.SelectMany(member => Elements(member.Value, component)),
        JsonArray array => array.SelectMany(child => Elements(child, component)),
        _ => []
    };
}
