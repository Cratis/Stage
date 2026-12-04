// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_locale_is_not_a_language_tag : given.a_localized_model
{
    [Theory]
    [InlineData("en-US-GB")]
    [InlineData("en-Latn-Latn")]
    [InlineData("abcd")]
    [InlineData("de-1901-1901")]
    [InlineData("de-1996-1901")]
    [InlineData("es-valencia-ES")]
    void should_refuse_to_emit_catalogs_and_name_the_locale(string locale)
    {
        _plan = Plan(new Dictionary<string, string> { ["projects.en.strings"] = English, [$"projects.{locale}.strings"] = Norwegian });

        _plan.Success.ShouldBeFalse();
        _plan.Artifacts.ShouldBeEmpty();
        Assert.Single(Errors(_plan, "STAGE-ESM-089")).ShouldContain($"'{locale}'");
    }

    [Theory]
    [InlineData("nb-no")]
    [InlineData("sr-Latn-RS")]
    [InlineData("es-419")]
    [InlineData("de-1901-1996")]
    [InlineData("en-GB-oxendict")]
    void should_admit_a_tag_arc_accepts(string locale)
    {
        _plan = Plan(new Dictionary<string, string> { ["projects.en.strings"] = English, [$"projects.{locale}.strings"] = Norwegian });

        Errors(_plan, "STAGE-ESM-089").ShouldBeEmpty();
        _plan.Success.ShouldBeTrue();
    }
}
