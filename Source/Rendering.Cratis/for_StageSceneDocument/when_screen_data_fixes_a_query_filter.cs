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

public class when_screen_data_fixes_a_query_filter
{
    const string Source = """
        module Work
          feature Projects
            slice StateView List
              readmodel Project
                id Uuid key
                class String
              query ListProjects => Project[]
                filter class String optional
              screen ActiveProjects
                data Project[] via query ListProjects
                  filter class = "Active"
              screen AllProjects
                data Project[] via query ListProjects
        """;

    [Fact]
    void should_attach_the_wire_argument_only_to_the_screen_that_fixes_it()
    {
        var model = Admitted();
        var profile = CratisRendering.CreateProfile("Work", new("Work", "Work"));
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id));
        var context = new SemanticApplicationContext(request, new("Work", "Work"));
        var screens = JsonNode.Parse(StageSceneDocument.Render(Scene(), context))!["screens"]!.AsArray();

        Assert.Equal("Active", (string?)DataProperties(screens, "ActiveProjects")["filters"]!["class"]);
        Assert.Null(DataProperties(screens, "AllProjects")["filters"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    void should_refuse_to_serve_data_when_the_fixed_filter_cannot_be_applied(bool unresolved)
    {
        var application = Admitted().Application;
        var module = application.Modules.Single();
        var feature = module.Features.Single();
        var slice = feature.Slices.Single();
        var screen = slice.Screens.Single(screen => screen.Name == "ActiveProjects");
        var data = screen.Data.Single();
        var query = slice.Queries.Single();
        var invalid = unresolved
            ? slice with { Queries = [query with { Filters = [] }] }
            : slice with { Screens = [screen with { Data = [data with { Filters = [data.Filters[0] with { Value = SemanticValue.Array([]) }] }] }] };
        var malformed = application with { Modules = [module with { Features = [feature with { Slices = [invalid] }] }] };

        var refusal = Assert.Throws<InvalidScreenDataFilter>(() => GeneratedScreenDataFilters.Apply(JsonNode.Parse(Scene())!.AsObject(), malformed));
        Assert.Equal(screen.Id, refusal.Screen);
    }

    // Screens reach the executable model by Screenplay's opt-in admission, as the Stage model loader does for a source that fixes a filter.
    static ExecutableSemanticModel Admitted()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Work"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("work"), "work", "Work.play", Source);
        var compilation = new SemanticModelCompiler().Compile("Work", SemanticDocumentSet.Create([document], catalog)).Value!;
        return global::Cratis.Screenplay.Ui.ExecutableScreens.Admit(new ScreenplayCompiler().Parse(Source).Value!, compilation).Compilation!.Model;
    }

    static string Scene() => CanonicalSceneJson.Serialize(StageSceneConversion.Visit(new ScreenplayCompiler().Parse(Source).Value!).ForRuntime());

    static JsonNode DataProperties(JsonArray screens, string name) => screens.Single(screen => (string?)screen!["name"] == name)!["slotContent"]!.AsObject()
        .SelectMany(slot => slot.Value!.AsArray()).Single(element => (string?)element!["componentName"] == "core:data")!["properties"]!;
}
