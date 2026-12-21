// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Scene.Model;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost;

public class when_loading_toolbar_actions_for_commands_that_share_a_name : given.a_model_path
{
    const string Billing = "Billing.Invoicing.IssueInvoice.Issue";
    const string Shipping = "Shipping.Dispatching.IssueLabel.Issue";

    const string Source = """
        concept InvoiceId : Uuid
        concept LabelId : Uuid
        module Billing
          feature Invoicing
            slice StateChange IssueInvoice
              command Issue
                invoiceId InvoiceId identifier
                invoiceNumber String
                produces InvoiceIssued
                  for invoiceId
                  invoiceNumber = invoiceNumber
              event InvoiceIssued
                invoiceNumber String
            slice StateView Invoices
              readmodel InvoiceRow
                invoiceId InvoiceId key
                invoiceNumber String
              query AllInvoices => InvoiceRow[]
              screen InvoiceDesk
                data InvoiceRow[] via query AllInvoices
                toolbar actions
                  item issueInvoice action Issue for item
                    choose invoiceId from query AllInvoices show invoiceNumber
        module Shipping
          feature Dispatching
            slice StateChange IssueLabel
              command Issue
                labelId LabelId identifier
                parcelCount Int
                produces LabelIssued
                  for labelId
                  parcelCount = parcelCount
              event LabelIssued
                parcelCount Int
            slice StateView Labels
              readmodel LabelRow
                labelId LabelId key
                address String
              query AllLabels => LabelRow[]
              screen ShippingDesk
                data LabelRow[] via query AllLabels
                toolbar actions
                  item issueLabel action Issue for item
                    choose labelId from query AllLabels show address
        """;

    [Fact]
    public async Task should_give_each_button_its_own_command_schema_and_picker()
    {
        await File.WriteAllTextAsync(_path, given.SceneModelSource.ForEngine("semantic") + "\n" + Source);
        var issues = new List<StageUnsupportedIssue>();
        var notes = new List<SemanticModelLoadDiagnostic>();
        var (_, scene) = await SemanticHost.LoadModel(_path, issues, notes);
        Assert.True(scene is not null, string.Join('\n', issues.Select(issue => issue.ToString()).Concat(notes.Select(note => note.ToString()))));
        var schemas = scene.CommandSchemas!;
        var screens = JsonSerializer.SerializeToNode(scene.Screens, SceneJson.Options)!.AsArray();

        (CommandOf(screens, "InvoiceDesk", "issueInvoice"), CommandOf(screens, "ShippingDesk", "issueLabel")).ShouldEqual((Billing, Shipping));
        (InputType(schemas[Billing], "invoiceNumber"), InputType(schemas[Shipping], "parcelCount")).ShouldEqual(("string", "integer"));
        (Picker(schemas[$"{Billing}|invoiceId|AllInvoices|invoiceNumber"], "invoiceId"),
            Picker(schemas[$"{Shipping}|labelId|AllLabels|address"], "labelId")).ShouldEqual(("AllInvoices", "AllLabels"));
        schemas.ContainsKey("Issue").ShouldBeFalse();
    }

    static string? CommandOf(JsonArray screens, string screen, string button) =>
        Buttons(screens.Single(candidate => candidate!["name"]!.GetValue<string>().Contains(screen, StringComparison.Ordinal)))
            .Single(item => item["id"]?.GetValue<string>() == button)["command"]?.GetValue<string>();

    static string? InputType(string schema, string input) => JsonNode.Parse(schema)!["properties"]![input]?["type"]?.GetValue<string>();

    static string? Picker(string schema, string input) => JsonNode.Parse(schema)!["properties"]![input]?["x-reference"]?["query"]?.GetValue<string>();

    static IEnumerable<JsonObject> Buttons(JsonNode? node) => node switch
    {
        JsonObject element when element["kind"] is JsonValue kind && kind.TryGetValue<string>(out var name) && name == "button" => [element],
        JsonObject element => element.SelectMany(member => Buttons(member.Value)),
        JsonArray array => array.SelectMany(Buttons),
        _ => []
    };
}
