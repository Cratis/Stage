// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticHost.given;
using Xunit;

namespace Cratis.Stage.Host.for_StageStrings;

public class when_resolving_the_model_default_locale : for_SemanticHost.given.a_model_path
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    async Task should_bootstrap_in_the_declared_locale_without_changing_dictionaries(bool semantic, bool declaresLocale)
    {
        var source = SceneModelSource.ForEngine(semantic ? "semantic" : "eventmodel");
        await File.WriteAllTextAsync(_path, declaresLocale ? "default locale NB\n" + source : source);
        await File.WriteAllTextAsync(Path.Combine(_directory, "a.en.strings"), "title = \"Invoices\"\n");
        await File.WriteAllTextAsync(Path.Combine(_directory, "z.nb.strings"), "title = \"Fakturaer\"\n");
        var modelPath = declaresLocale ? _path : _directory;
        var strings = new StageStrings(modelPath);
        var issues = new List<StageUnsupportedIssue>();
        var ready = semantic
            ? (await SemanticHost.LoadModel(modelPath, issues, strings: strings)).Model is not null
            : await EventModelHost.LoadModel(modelPath, issues, strings: strings) is not null;

        Assert.True(ready, string.Join(Environment.NewLine, issues.Select(issue => issue.Details)));
        issues.ShouldBeEmpty();
        string[] expectedLocales = declaresLocale ? ["nb", "en"] : ["en", "nb"];
        Assert.Equal(expectedLocales, strings.Locales());
        strings.Dictionary("en")["title"].ShouldEqual("Invoices");
        strings.Dictionary("nb")["title"].ShouldEqual("Fakturaer");
    }
}
