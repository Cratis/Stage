// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_translation_renames_a_placeholder : given.a_localized_model
{
    string[] _errors = [];

    void Because()
    {
        _plan = Plan(new Dictionary<string, string>
        {
            ["projects.en.strings"] = English,
            ["projects.nb-no.strings"] = "project.name = \"Prosjektnavn er påkrevd\"\ntitle = \"Det er '{braces}' for {navn}\"\n"
        });
        _errors = Errors(_plan, "STAGE-ESM-086");
    }

    [Fact] void should_fail_without_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact] void should_report_the_missing_and_the_unknown_placeholder() => _errors.Length.ShouldEqual(2);
    [Fact] void should_name_the_key_and_locale_in_each() => _errors.All(error => error.Contains("'title'", StringComparison.Ordinal) && error.Contains("'nb-no'", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_name_the_missing_placeholder() => _errors.Count(error => error.Contains("'{name}'", StringComparison.Ordinal)).ShouldEqual(1);
    [Fact] void should_name_the_unknown_placeholder() => _errors.Count(error => error.Contains("'{navn}'", StringComparison.Ordinal)).ShouldEqual(1);
    [Fact] void should_not_read_quoted_braces_as_a_placeholder() => _errors.Any(error => error.Contains("braces", StringComparison.Ordinal)).ShouldBeFalse();
}
