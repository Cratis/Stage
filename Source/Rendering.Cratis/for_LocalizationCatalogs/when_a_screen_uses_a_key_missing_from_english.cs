// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_screen_uses_a_key_missing_from_english : given.a_localized_model
{
    const string Screen = Source + "\n      screen Overview\n        title $strings.overview.title\n";

    string[] _errors = [];

    void Because()
    {
        _plan = Plan(
            new Dictionary<string, string>
            {
                ["projects.en.strings"] = English,
                ["projects.nb.strings"] = Norwegian + "overview.title = \"Oversikt\"\n"
            },
            source: Screen);
        _errors = Errors(_plan, "STAGE-ESM-082");
    }

    [Fact] void should_fail_without_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact] void should_report_it_once() => _errors.Length.ShouldEqual(1);
    [Fact] void should_name_the_used_key() => _errors[0].ShouldContain("$strings.overview.title");
    [Fact] void should_name_the_locale_that_defines_it() => _errors[0].ShouldContain("'nb'");
}
