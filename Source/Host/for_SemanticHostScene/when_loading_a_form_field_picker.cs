// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Scene.Model.Elements;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHostScene;

public class when_loading_a_form_field_picker : Specification
{
    string _directory = null!;

    void Establish()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"stage-unsupported-ui-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void should_include_the_picker_on_the_action_in_a_synthesized_screen()
    {
        const string source = """
            module Work
              form ItemForm for Assign
                field owner
                  choose from query AllOwners show name
              feature Items
                slice StateChange Assign
                  command Assign
                    id Uuid identifier
                    owner Uuid
                    produces Assigned
                      for id
                      owner = owner
                  event Assigned
                    owner Uuid
                slice StateView Owners
                  readmodel OwnerRow
                    id Uuid key
                    name String
                  query AllOwners => OwnerRow[]
            """;

        var plan = compiled_plan.From(source);
        var path = Path.Combine(_directory, "Navigation.play");
        File.WriteAllText(path, source);
        var scene = SemanticHostScene.Load(path, plan.Model);
        scene.ConversionDiagnostics.ShouldNotContain(diagnostic => diagnostic.Code == UiSyntaxAdmission.PickerDiagnosticCode);
        var action = scene.Screens.Single(screen => screen.Name == "Assign").SlotContent.Values.SelectMany(elements => elements)
            .OfType<ExternalComponent>().Single(element => element.ComponentName == "core:action");
        var schema = JsonNode.Parse((string)action.Properties[SceneSynthesizer.SchemaProperty]!)!;
        var reference = schema["properties"]!["owner"]!["x-reference"]!;
        reference["query"]!.GetValue<string>().ShouldEqual("AllOwners");
        reference["value"]!.GetValue<string>().ShouldEqual("id");
        reference["label"]!.GetValue<string>().ShouldEqual("name");
    }

    void Destroy() => Directory.Delete(_directory, recursive: true);
}
