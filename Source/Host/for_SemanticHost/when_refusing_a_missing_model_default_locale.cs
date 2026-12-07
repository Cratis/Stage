// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost;

public class when_refusing_a_missing_model_default_locale : given.a_model_path
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    async Task should_refuse_to_start_with_the_located_diagnostic(bool semantic)
    {
        var source = given.SceneModelSource.ForEngine(semantic ? "semantic" : "eventmodel");
        await File.WriteAllTextAsync(_path, "\ndefault locale nb\n" + source);
        await File.WriteAllTextAsync(Path.Combine(_directory, "a.en.strings"), "title = \"Invoices\"\n");
        var issues = new List<StageUnsupportedIssue>();
        if (semantic)
        {
            var (model, scene) = await SemanticHost.LoadModel(_directory, issues);
            model.ShouldBeNull();
            scene.ShouldBeNull();
        }
        else
        {
            (await EventModelHost.LoadModel(_directory, issues)).ShouldBeNull();
        }

        var issue = Assert.Single(issues);
        issue.Artifact.ShouldContain("model.play(2,");
        issue.Details.ShouldContain("PLAY1174");
    }
}
