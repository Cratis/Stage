// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_using_norwegian_locale_tags : given.a_localized_model
{
    [Theory]
    [InlineData("no")]
    [InlineData("no-NO")]
    void should_emit_the_translation_under_the_canonical_norwegian_tag(string locale)
    {
        var plan = Plan(new Dictionary<string, string> { ["projects.en.strings"] = English, [$"projects.{locale}.strings"] = Norwegian });

        plan.Success.ShouldBeTrue();
        var catalogs = Catalogs(plan);
        var messages = JsonSerializer.Deserialize<Dictionary<string, string>>(catalogs[$"locales/{locale}/project.json"])!;
        messages["app.project.name"].ShouldEqual("Prosjektnavn er påkrevd");
    }
}
