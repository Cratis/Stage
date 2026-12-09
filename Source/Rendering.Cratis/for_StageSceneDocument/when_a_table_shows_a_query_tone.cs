// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Scene;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_StageSceneDocument;

public class when_a_table_shows_a_query_tone : Specification
{
    JsonObject _table = null!;
    JsonObject _status = null!;
    JsonObject _plain = null!;

    void Because()
    {
        var model = invoice_model.Compile(a_query_tone_model.Source);
        var profile = CratisRendering.CreateProfile("Invoices", new("Invoices", "Invoices"));
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id));
        var context = new SemanticApplicationContext(request, new("Invoices", "Invoices"));
        var result = StageSceneDocument.Render(
            """
            {"screens":[{"name":"Open","slotContent":{"content":[{"componentName":"core:data","properties":{"query":"ListOpenInvoices","isCollection":true}},{"componentName":"core:table","properties":{"typeName":"Invoices.Billing.Invoicing.Lookup.InvoiceSummary"},"slots":{"columns":[{"componentName":"core:column","properties":{"property":"number","label":"Number"}},{"componentName":"core:column","properties":{"property":"dueState","label":"Due"}}]}}]}}]}
            """,
            context);
        _table = JsonNode.Parse(result)!["screens"]![0]!["slotContent"]!["content"]![1]!.AsObject();
        var columns = _table["slots"]!["columns"]!.AsArray();
        _plain = columns[0]!["properties"]!.AsObject();
        _status = columns[1]!["properties"]!.AsObject();
    }

    [Fact] void should_name_the_tone_field_of_the_bound_query() => _table["properties"]!["toneField"]!.GetValue<string>().ShouldEqual("dueStateTone");
    [Fact] void should_make_the_words_column_a_status_column() => _status["kind"]!.GetValue<string>().ShouldEqual("status");
    [Fact] void should_map_each_label_to_its_tone() => ((string?)_status["tones"]!["Overdue"]).ShouldEqual("danger");
    [Fact] void should_map_the_fallback_label() => ((string?)_status["tones"]!["Not due"]).ShouldEqual("success");
    [Fact] void should_leave_other_columns_alone() => _plain.ContainsKey("kind").ShouldBeFalse();
}
