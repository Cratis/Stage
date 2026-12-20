// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Scene;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_StageSceneDocument;

public class when_rendering_an_authored_field_picker : Specification
{
    (string Query, string Value, string Label) _schemaReference;
    (string Query, string Value, string Label) _actionReference;

    void Because()
    {
        const string source = """
            module Work
              form ItemForm for Assign
                field assign
                  choose from query AllOwners show displayName
              feature Items
                slice StateChange Assign
                  command Assign
                    assign Uuid identifier
                    produces Assigned
                      for assign
                      owner = assign
                  event Assigned
                    owner Uuid
                  screen Assignment
                    title "Assignment"
                slice StateView Owners
                  readmodel OwnerRow
                    id Uuid key
                    displayName String
                  query AllOwners => OwnerRow[]
                  screen Owners
                    title "Owners"
                    action Assign for screen
                    toolbar actions
                      button assign title "Assign" slice Work.Items.Assign
            """;
        var model = invoice_model.Compile(source);
        var profile = CratisRendering.CreateProfile("Work", new("Work", "Work"));
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id));
        var context = new SemanticApplicationContext(request, new("Work", "Work"));
        var scene = StageSceneConversion.Visit(new ScreenplayCompiler().Parse(source).Value!);
        var result = JsonNode.Parse(StageSceneDocument.Render(CanonicalSceneJson.Serialize(scene.ForRuntime()), context))!;
        _schemaReference = ReferenceIn(result["commandSchemas"]!["Assign"]!.GetValue<string>());
        var slots = result["screens"]!.AsArray().Single(screen => screen!["name"]!.GetValue<string>() == "Owners")!["slotContent"]!.AsObject();
        var action = slots.SelectMany(slot => slot.Value!.AsArray()).Single(element => element?["componentName"]?.GetValue<string>() == "core:action");
        _actionReference = ReferenceIn(action!["properties"]!["schema"]!.GetValue<string>());
    }

    [Fact] void should_use_the_authored_query_key_and_label_for_the_wire_property() => _schemaReference.ShouldEqual(("AllOwners", "id", "displayName"));
    [Fact] void should_offer_the_same_picker_on_the_screen_action() => _actionReference.ShouldEqual(_schemaReference);

    static (string Query, string Value, string Label) ReferenceIn(string schema)
    {
        var reference = JsonNode.Parse(schema)!["properties"]!["assign_"]!["x-reference"]!;
        return (reference["query"]!.GetValue<string>(), reference["value"]!.GetValue<string>(), reference["label"]!.GetValue<string>());
    }
}
