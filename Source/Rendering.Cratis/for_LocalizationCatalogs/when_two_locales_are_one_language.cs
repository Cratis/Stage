// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_two_locales_are_one_language : given.a_localized_model
{
    [Theory]
    [InlineData("en", "eng")]
    [InlineData("nb", "nob")]
    [InlineData("deu", "ger")]
    [InlineData("nb-NO", "nob-no")]
    void should_refuse_to_emit_catalogs_and_name_both_spellings(string first, string second)
    {
        _plan = Plan(new Dictionary<string, string>
        {
            ["projects.en.strings"] = English,
            [$"projects.{first}.strings"] = English,
            [$"projects.{second}.strings"] = English
        });

        _plan.Success.ShouldBeFalse();
        _plan.Artifacts.ShouldBeEmpty();
        var error = Assert.Single(Errors(_plan, "STAGE-ESM-089"));
        error.ShouldContain($"'{first}'");
        error.ShouldContain($"'{second}'");
    }
}
