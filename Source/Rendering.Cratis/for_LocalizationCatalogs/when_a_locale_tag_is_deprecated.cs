// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_locale_tag_is_deprecated : given.a_localized_model
{
    [Theory]
    [InlineData("iw", "he")]
    [InlineData("in", "id")]
    [InlineData("ji", "yi")]
    [InlineData("jw", "jv")]
    [InlineData("mo", "ro")]
    [InlineData("sh", "sr-Latn")]
    [InlineData("sh-cyrl-rs", "sr-Cyrl-RS")]
    [InlineData("tl", "fil")]
    [InlineData("cmn", "zh")]
    [InlineData("en-UK", "en-GB")]
    [InlineData("ru-SU", "ru-RU")]
    [InlineData("ru-Latn-SU", "ru-Latn-RU")]
    [InlineData("sr-YU", "sr-RS")]
    [InlineData("de-DD", "de-DE")]
    [InlineData("fr-ZR", "fr-CD")]
    [InlineData("my-BU", "my-MM")]
    [InlineData("pt-TP", "pt-TL")]
    [InlineData("cmn-hans-UK", "zh-Hans-GB")]
    [InlineData("IW-il", "he-IL")]
    [InlineData("no-bok", "nb")]
    [InlineData("zh-min-nan", "nan")]
    void should_refuse_to_emit_catalogs_and_name_the_replacement(string locale, string replacement)
    {
        var file = $"translations/projects.{locale}.strings";
        _plan = Plan(new Dictionary<string, string> { ["projects.en.strings"] = English, [file] = Norwegian });

        _plan.Success.ShouldBeFalse();
        _plan.Artifacts.ShouldBeEmpty();
        var error = Assert.Single(Errors(_plan, "STAGE-ESM-088"));
        error.ShouldContain($"'{locale}'");
        error.ShouldContain(file);
        error.ShouldContain($"'{replacement}'");
    }
}
