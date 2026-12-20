// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_value_is_not_a_valid_message : given.a_localized_model
{
    string[] _errors = [];

    void Because()
    {
        _plan = Plan(new Dictionary<string, string>
        {
            ["projects.en.strings"] = English,
            ["projects.nb-no.strings"] = "project.name = \"Navn } mangler\"\n"
        });
        _errors = Errors(_plan, "STAGE-ESM-085");
    }

    [Fact] void should_fail_without_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact] void should_report_it_once() => _errors.Length.ShouldEqual(1);
    [Fact] void should_name_the_key() => _errors[0].ShouldContain("'project.name'");
    [Fact] void should_name_the_locale() => _errors[0].ShouldContain("'nb-no'");
    [Fact] void should_name_the_position() => _errors[0].ShouldContain("position 5");
}
