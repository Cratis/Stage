// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_using_norwegian_locale_tags : given.a_localized_model
{
    [Theory]
    [InlineData("no")]
    [InlineData("no-NO")]
    [InlineData("nb")]
    [InlineData("nb-NO")]
    void should_emit_the_translation_under_the_authored_locale_tag(string locale)
    {
        var plan = Plan(new Dictionary<string, string> { ["projects.en.strings"] = English, [$"projects.{locale}.strings"] = Norwegian });

        plan.Success.ShouldBeTrue();
        var catalogs = Catalogs(plan);
        var messages = JsonSerializer.Deserialize<Dictionary<string, string>>(catalogs[$"locales/{locale}/project.json"])!;
        messages["app.project.name"].ShouldEqual("Prosjektnavn er påkrevd");
    }

    [Theory]
    [InlineData("no", "nb")]
    [InlineData("no-NO", "nb-NO")]
    void should_warn_with_the_source_file_and_suggested_tag(string locale, string suggestion)
    {
        var file = $"translations/projects.{locale}.strings";
        var plan = Plan(new Dictionary<string, string> { ["projects.en.strings"] = English, [file] = Norwegian });

        var diagnostic = Assert.Single(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-091");
        diagnostic.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Warning);
        diagnostic.Message.ShouldContain(file);
        diagnostic.Message.ShouldContain($"'{suggestion}'");
    }

    [Theory]
    [InlineData("nb")]
    [InlineData("nb-NO")]
    void should_not_warn_for_bokmal_tags(string locale)
    {
        var plan = Plan(new Dictionary<string, string> { ["projects.en.strings"] = English, [$"projects.{locale}.strings"] = Norwegian });

        Assert.DoesNotContain(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-091");
    }
}
