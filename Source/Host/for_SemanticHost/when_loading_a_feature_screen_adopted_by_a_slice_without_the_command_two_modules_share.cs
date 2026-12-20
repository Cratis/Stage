// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Scene.Model;
using Cratis.Specifications;
using Cratis.Stage.Api;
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

    JsonNode _schema = null!;

    async Task Because()
    {
        await File.WriteAllTextAsync(_path, given.SceneModelSource.ForEngine("semantic") + "\n" + Source);
        var (model, scene) = await SemanticHost.LoadModel(_path, []);
        Assert.True(model is not null && scene is not null);

        var screens = JsonSerializer.SerializeToNode(SceneSynthesizer.Synthesize(scene, model.Model).Screens, SceneJson.Options)!.AsArray();
        var desk = screens.Single(screen => screen!["name"]!.GetValue<string>().Contains("Desk", StringComparison.Ordinal))!;
        _schema = JsonNode.Parse(Actions(desk).Single()["properties"]![SceneSynthesizer.SchemaProperty]!.GetValue<string>())!;
    }

    [Fact]
    void should_give_the_action_the_sibling_slice_commands_picker() =>
        _schema["properties"]!["customer"]!["x-reference"]?["query"]?.GetValue<string>().ShouldEqual("AllCustomers");

    static IEnumerable<JsonObject> Actions(JsonNode? node) => node switch
    {
        JsonObject element when element["componentName"]?.GetValue<string>() == "core:action" => [element],
        JsonObject element => element.SelectMany(member => Actions(member.Value)),
        JsonArray array => array.SelectMany(Actions),
        _ => []
    };
}
