// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Xunit;

namespace Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader;

public class when_loading_a_screen_with_a_data_bound_title
{
    [Theory]
    [InlineData("\"Project\"")]
    [InlineData("$strings.project.title")]
    async Task should_admit_the_title_and_the_data_it_reads(string fallback)
    {
        var root = Directory.CreateTempSubdirectory("stage-screen-title-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "work.play"), $$"""
                module Work
                  feature Projects
                    slice StateView ProjectDetails
                      readmodel Project
                        id Uuid key
                        name String
                      query FindProject => Project optional
                        by id Uuid
                      screen Details
                        title {{fallback}} from data Project.name
                        data Project via query FindProject by id
                """);
            var result = await SemanticModelLoader.LoadAsync(root.FullName, [], null, "Work");
            Assert.True(result.Success, string.Join('\n', result.Diagnostics));
            var application = result.Loaded!.Model.Application;
            var screen = application.Modules.Single().Features.Single().Slices.Single().Screens.Single();
            Assert.NotNull(screen.TitleFrom);
            Assert.Equal(screen.Data.Single().Query, screen.TitleFrom.Data);
            Assert.Equal("name", screen.TitleFrom.Property);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
