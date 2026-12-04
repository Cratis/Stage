// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_used_key_is_missing_from_english : given.a_localized_model
{
    string[] _errors = [];

    void Because()
    {
        _plan = Plan(
            new Dictionary<string, string>
            {
                ["projects.en.strings"] = "shared.required = \"Required\"\n",
                ["projects.nb-no.strings"] = "project.name = \"Prosjektnavn er påkrevd\"\nshared.required = \"Påkrevd\"\n"
            },
            "nb-no");
        _errors = Errors(_plan, "STAGE-ESM-082");
    }

    [Fact] void should_fail_without_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact] void should_report_it_once() => _errors.Length.ShouldEqual(1);
    [Fact] void should_name_the_used_key() => _errors[0].ShouldContain("$strings.project.name");
    [Fact] void should_name_the_locale_that_defines_it() => _errors[0].ShouldContain("'nb-no'");
}
