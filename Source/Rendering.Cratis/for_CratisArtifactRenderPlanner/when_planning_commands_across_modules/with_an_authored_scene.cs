// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json.Nodes;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_commands_across_modules;

public class with_an_authored_scene : two_modules_declaring_commands
{
    const string Authored = """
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
              screen Customers
                title "Customers"
                action Issue for screen
        module Shipping
          feature Dispatching
            slice StateChange IssueLabel
              command Issue
                labelId Uuid identifier
                carrier String
                produces LabelIssued
                  for labelId
                  carrier = carrier
              event LabelIssued
                carrier String
              screen Labels
                title "Labels"
                action Issue for screen
        """;

    ArtifactRenderPlan _plan = null!;
    JsonNode _scene = null!;
    JsonNode _runtime = null!;

    void Because()
    {
        _plan = PlanAuthored(Authored);
        _scene = JsonNode.Parse(Text(_plan, "scene.json"))!;
        _runtime = JsonNode.Parse(Text(_plan, "src/stage-scene.json"))!;
    }

    [Fact] void should_be_publishable() => _plan.Success.ShouldBeTrue();

    [Theory]
    [InlineData("Customers", BillingKey)]
    [InlineData("Labels", ShippingKey)]
    void should_resolve_each_screen_action_to_its_own_command(string screen, string key) =>
        Actions(_scene, screen).ShouldContainOnly(key);

    [Fact]
    void should_keep_the_authored_picker_with_the_command_its_form_submits()
    {
        var action = ActionsOn(_runtime, "Customers").Single();
        action["command"]!.GetValue<string>().ShouldEqual(BillingKey);
        var schema = JsonNode.Parse(action["schema"]!.GetValue<string>())!;
        schema["properties"]!["customer"]!["x-reference"]!["query"]!.GetValue<string>().ShouldEqual("AllCustomers");
    }

    static string[] Actions(JsonNode scene, string screen) => [.. ActionsOn(scene, screen).Select(action => action["command"]!.GetValue<string>())];

    static IEnumerable<JsonNode> ActionsOn(JsonNode scene, string screen) =>
        Components(scene["screens"]!.AsArray().Single(candidate => candidate!["name"]!.GetValue<string>() == screen))
            .Where(component => component["componentName"]?.GetValue<string>() == "core:action")
            .Select(component => component["properties"]!);

    static IEnumerable<JsonObject> Components(JsonNode? node) => node switch
    {
        JsonObject element => new[] { element }.Concat(element.SelectMany(member => Components(member.Value))),
        JsonArray array => array.SelectMany(Components),
        _ => []
    };
}
#endif
