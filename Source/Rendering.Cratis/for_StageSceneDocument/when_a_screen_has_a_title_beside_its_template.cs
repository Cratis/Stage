// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Scene;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_StageSceneDocument;

public class when_a_screen_has_a_title_beside_its_template
{
    const string Source = """
        type CustomerLabel
          display_name String

        module Work
          feature Projects
            slice StateView List
              readmodel Project
                id Uuid key
                project_customer CustomerLabel
              query FindProject => Project optional
                by id Uuid
              screen Details
                title "Project" from data Project.project_customer.display_name
                template FilteredList
                  main
                    title "Overview"
                    data Project via query FindProject by id
        """;

    [Fact]
    void should_keep_both_titles_and_attach_the_property_path_to_the_data_in_the_slot()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Work"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("work"), "work", "Work.play", Source);
        var compilation = new SemanticModelCompiler().Compile("Work", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join('\n', compilation.Diagnostics));
        var syntax = new ScreenplayCompiler().Parse(Source);
        Assert.True(syntax.Success, string.Join('\n', syntax.Diagnostics));
        var admitted = global::Cratis.Screenplay.Ui.ExecutableScreens.Admit(syntax.Value!, compilation.Value!);
        Assert.True(admitted.Success, string.Join('\n', admitted.Refusals));
        var model = admitted.Compilation!.Model;
        var profile = CratisRendering.CreateProfile("Work", new("Work", "Work"));
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id));
        var scene = CanonicalSceneJson.Serialize(StageSceneConversion.Visit(syntax.Value!).ForRuntime());
        var screens = JsonNode.Parse(StageSceneDocument.Render(scene, new SemanticApplicationContext(request, new("Work", "Work"))))!["screens"]!.AsArray();

        var screen = screens.Single(candidate => (string?)candidate!["name"] == "Details")!;
        var elements = screen["slotContent"]!.AsObject().SelectMany(slot => slot.Value!.AsArray()).ToArray();

        Assert.Equal("Project", (string?)screen["title"]);
        Assert.Equal("projectCustomer.displayName", (string?)Properties(elements, "core:data")["titleFrom"]);
        Assert.Equal("Overview", (string?)Properties(elements, "core:title")["text"]);
    }

    static JsonNode Properties(JsonNode?[] elements, string componentName) =>
        elements.Single(element => (string?)element!["componentName"] == componentName)!["properties"]!;
}
