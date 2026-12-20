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

public class when_rendering_an_item_toolbar_choice : Specification
{
    JsonObject _schemas;

    void Because()
    {
        const string source = """
            concept ItemId : Uuid
            module Work
              feature Items
                slice StateChange Assign
                  command Assign
                    id ItemId identifier
                    title String
                    produces Assigned
                      for id
                      title = title
                  event Assigned
                    title String
                slice StateView Items
                  readmodel ItemRow
                    id ItemId key
                    title String
                  query AllItems => ItemRow[]
                  screen Items
                    data ItemRow[] via query AllItems
                    toolbar actions
                      item assign action Assign for item
                        label "Assign"
                        parameter title from item.title
                        choose id from query AllItems show title
            """;
        var model = invoice_model.Compile(source);
        var profile = CratisRendering.CreateProfile("Work", new("Work", "Work"));
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id));
        var context = new SemanticApplicationContext(request, new("Work", "Work"));
        var scene = StageSceneConversion.Visit(new ScreenplayCompiler().Compile(source).Value!);
        var result = JsonNode.Parse(StageSceneDocument.Render(CanonicalSceneJson.Serialize(scene.ForRuntime()), context))!;
        _schemas = result["commandSchemas"]!.AsObject();
    }

    [Fact]
    void should_use_the_authored_picker_only_for_the_item_action()
    {
        var reference = ReferenceIn(_schemas["Assign|id|AllItems|title"]!);
        (reference!["query"]!.GetValue<string>(), reference["value"]!.GetValue<string>(), reference["label"]!.GetValue<string>()).ShouldEqual(("AllItems", "id", "title"));
        ReferenceIn(_schemas["Assign"]!).ShouldBeNull();
    }

    static JsonNode? ReferenceIn(JsonNode schema) => JsonNode.Parse(schema.GetValue<string>())!["properties"]!["id"]!["x-reference"];
}
