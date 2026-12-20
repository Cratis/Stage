// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_the_model_has_no_english_strings : given.a_localized_model
{
    string[] _errors = [];

    void Because()
    {
        _plan = Plan(new Dictionary<string, string> { ["projects.nb-no.strings"] = "project.name = \"Prosjektnavn\"\nshared.required = \"Påkrevd\"\n" }, "nb-no");
        _errors = Errors(_plan, "STAGE-ESM-082");
    }

    [Fact] void should_fail_without_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact] void should_report_it_once() => _errors.Length.ShouldEqual(1);
    [Fact] void should_name_a_used_key() => _errors[0].ShouldContain("$strings.project.name");
    [Fact] void should_ask_for_english_strings() => _errors[0].ShouldContain(".en.strings");
}
