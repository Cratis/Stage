// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Model.Elements;
using Cratis.Stage.Api;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHostScene;

public class when_loading_a_data_bound_screen_title
{
    const string Source = """
        module Projects
          feature Lookup
            slice StateView Find
              readmodel Project
                id Uuid key
                display_name String
              query ProjectById => Project?
                by id Uuid
              screen Details
                title "Project" from data Project.display_name
                data Project via query ProjectById by id
        """;

    [Fact]
    async Task should_serve_the_title_source_with_the_modeled_property_name()
    {
        var root = Directory.CreateTempSubdirectory("stage-host-screen-title-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "projects.play"), Source);
            var result = await SemanticModelLoader.LoadAsync(root.FullName, [], null, "Projects");
            Assert.True(result.Success, string.Join('\n', result.Diagnostics));
            var scene = SemanticHostScene.Load(root.FullName, result.Loaded!.Model);
            var data = scene.Screens.Single(screen => screen.Name == "Details").SlotContent.Values.SelectMany(elements => elements)
                .OfType<ExternalComponent>().Single(component => component.ComponentName == "core:data");
            Assert.Equal("display_name", data.Properties["titleFrom"]);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
