// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Scene.Model;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost;

public class when_loading_a_form_field_picker_for_a_command_name_two_modules_share : given.a_model_path
{
    const string Source = """
        module Billing
          form IssueForm for Issue
            field customer
              choose from query AllCustomers show name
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
            slice StateView Customers
              readmodel CustomerRow
                id Uuid key
                name String
              query AllCustomers => CustomerRow[]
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

    [Fact]
    public async Task should_offer_the_picker_only_on_the_command_its_form_submits()
    {
        await File.WriteAllTextAsync(_path, given.SceneModelSource.ForEngine("semantic") + "\n" + Source);
        var (model, scene) = await SemanticHost.LoadModel(_path, []);
        model.ShouldNotBeNull();
        scene.ShouldNotBeNull();

        await using var app = WebApplication.CreateBuilder().Build();
        var routes = StageRoutes.For(new StageSceneRoutes(scene, app.Services, NullLogger.Instance), model.Model);
        Picker(routes, ".IssueInvoice.Issue").ShouldEqual("AllCustomers");
        Picker(routes, ".IssueLabel.Issue").ShouldBeNull();
    }

    [Fact]
    public async Task should_embed_the_picker_only_in_the_synthesized_action_of_the_command_its_form_submits()
    {
        await File.WriteAllTextAsync(_path, given.SceneModelSource.ForEngine("semantic") + "\n" + Source);
        var (model, scene) = await SemanticHost.LoadModel(_path, []);
        model.ShouldNotBeNull();
        scene.ShouldNotBeNull();

        var screens = JsonSerializer.SerializeToNode(SceneSynthesizer.Synthesize(scene, model.Model).Screens, SceneJson.Options)!.AsArray();
        Embedded(screens, "IssueInvoice").ShouldEqual("AllCustomers");
        Embedded(screens, "IssueLabel").ShouldBeNull();
    }

    static string? Embedded(JsonArray screens, string slice)
    {
        var screen = screens.Single(candidate => candidate!["name"]!.GetValue<string>().Contains(slice, StringComparison.Ordinal))!;
        var schema = Actions(screen).Single()["properties"]![SceneSynthesizer.SchemaProperty]!.GetValue<string>();
        return JsonNode.Parse(schema)!["properties"]!["customer"]!["x-reference"]?["query"]?.GetValue<string>();
    }

    static IEnumerable<JsonObject> Actions(JsonNode? node) => node switch
    {
        JsonObject element when element["componentName"]?.GetValue<string>() == "core:action" => [element],
        JsonObject element => element.SelectMany(member => Actions(member.Value)),
        JsonArray array => array.SelectMany(Actions),
        _ => []
    };

    static string? Picker(StageRoutes routes, string command) =>
        JsonNode.Parse(routes.CommandSchemas.Single(entry => entry.Key.EndsWith(command, StringComparison.Ordinal)).Value)!["properties"]!["customer"]!["x-reference"]?["query"]?.GetValue<string>();
}
