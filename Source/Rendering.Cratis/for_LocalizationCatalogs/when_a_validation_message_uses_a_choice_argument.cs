// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_validation_message_uses_a_choice_argument : given.a_localized_model
{
    void Because() => _plan = Plan(new Dictionary<string, string>
    {
        ["projects.en.strings"] = "project.name = \"Use {count, plural, one {# name} other {# names}}\"\nshared.required = \"Required\"\n",
        ["projects.nb.strings"] = "project.name = \"Bruk {count, plural, one {# navn} other {# navn}}\"\n"
    });

    [Fact]
    void should_refuse_the_plan_and_locate_the_argument_in_each_locale()
    {
        _plan.Artifacts.ShouldBeEmpty();
        var errors = Errors(_plan, "STAGE-ESM-090");
        errors.Length.ShouldEqual(2);
        errors.All(error => error.Contains("'project.name'", StringComparison.Ordinal) && error.Contains("'{count}'", StringComparison.Ordinal)).ShouldBeTrue();
        errors.Single(error => error.Contains("'en'", StringComparison.Ordinal)).ShouldContain("position 4");
        errors.Single(error => error.Contains("'nb'", StringComparison.Ordinal)).ShouldContain("position 5");
    }
}
