// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json.Nodes;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_commands_across_modules;

public class with_a_free_screen_adopted_by_another_module : two_modules_declaring_commands
{
    // The desk is declared in Billing, where its action names Billing's command, and only a Shipping slice adopts it.
    const string Authored = """
        module Billing
          screen Desk
            title "Desk"
            action Issue for screen
          feature Invoicing
            slice StateChange IssueInvoice
              command Issue
                invoiceId Uuid identifier
                description String
                produces InvoiceIssued
                  for invoiceId
                  description = description
              event InvoiceIssued
                description String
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
              uses screen Desk
        """;

    ArtifactRenderPlan _plan = null!;
    JsonNode _desk = null!;

    void Because()
    {
        _plan = PlanAuthored(Authored);
        _desk = JsonNode.Parse(Text(_plan, "scene.json"))!["screens"]!.AsArray().Single(screen => screen!["name"]!.GetValue<string>() == "Desk")!;
    }

    [Fact] void should_resolve_the_action_where_the_screen_is_declared() => Actions(_desk).ShouldContainOnly(BillingKey);

    static IEnumerable<string> Actions(JsonNode? node) => node switch
    {
        JsonObject element when element["componentName"]?.GetValue<string>() == "core:action" => [element["properties"]!["command"]!.GetValue<string>()],
        JsonObject element => element.SelectMany(member => Actions(member.Value)),
        JsonArray array => array.SelectMany(Actions),
        _ => []
    };
}
#endif
