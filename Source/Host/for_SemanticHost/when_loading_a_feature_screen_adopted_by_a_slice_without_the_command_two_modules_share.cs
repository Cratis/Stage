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

public class when_loading_a_feature_screen_adopted_by_a_slice_without_the_command_two_modules_share : given.a_model_path
{
    // The desk is declared in Billing's Invoicing feature and adopted by a slice there that does not declare Issue; its action
    // names the Issue a sibling slice declares, not the one Shipping declares.
    const string Source = """
        module Billing
          form IssueForm for Issue
            field customer
              choose from query AllCustomers show name
          feature Invoicing
            screen Desk
              title "Desk"
              action Issue for screen
            slice StateView Customers
              readmodel CustomerRow
                id Uuid key
                name String
              query AllCustomers => CustomerRow[]
              uses screen Desk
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
            slice StateChange IssueLabel
              command Issue
                labelId Uuid identifier
                customer Uuid
                produces LabelIssued
                  for labelId
                  customer = customer
              event LabelIssued
                customer Uuid
        """;

    const string BillingRoute = "/api/billing/invoicing/issue-invoice";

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
                Properties = new Dictionary<string, object?> { ["command"] = "Issue" },
                Slots = new Dictionary<string, IReadOnlyList<SceneElement>>()
            }]
        };
        var enriched = SceneSynthesizer.Synthesize(scene with { Screens = [desk with { SlotContent = slots }] }, model.Model);
        await using var app = WebApplication.CreateBuilder().Build();
        app.MapPost(BillingRoute, () => Results.Ok()).WithName("ExecuteStage.Billing.Invoicing.IssueInvoice.Issue");
        app.MapPost("/api/shipping/dispatching/issue-label", () => Results.Ok()).WithName("ExecuteStage.Shipping.Dispatching.IssueLabel.Issue");
        var endpoints = new CompositeEndpointDataSource(((IEndpointRouteBuilder)app).DataSources);
        var routed = StageSceneRoutes.WithRoutes(enriched, endpoints, NullLogger.Instance);
        var screen = JsonSerializer.SerializeToNode(routed.Screens.Single(), SceneJson.Options)!;
        _action = Properties(screen, "core:action");
        _form = Properties(screen, "Stage:commandForm");
    }

    [Fact]
    void should_give_the_action_the_sibling_slice_commands_picker() =>
        JsonNode.Parse(_action[SceneSynthesizer.SchemaProperty]!.GetValue<string>())!["properties"]!["customer"]!["x-reference"]?["query"]?.GetValue<string>().ShouldEqual("AllCustomers");

    [Fact]
    void should_route_the_action_and_form_to_the_sibling_slice_command() =>
        (_action["route"]?.GetValue<string>(), _form["route"]?.GetValue<string>()).ShouldEqual((BillingRoute, BillingRoute));

    static JsonObject Properties(JsonNode screen, string component) => Elements(screen, component).Single()["properties"]!.AsObject();

    static IEnumerable<JsonObject> Elements(JsonNode? node, string component) => node switch
    {
        JsonObject element when element["componentName"]?.GetValue<string>() == component => [element],
        JsonObject element => element.SelectMany(member => Elements(member.Value, component)),
        JsonArray array => array.SelectMany(child => Elements(child, component)),
        _ => []
    };
}
