// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_validation_message_uses_an_icu_placeholder : given.a_localized_model
{
    [Theory]
    [InlineData("name not empty message $strings.project.name")]
    [InlineData("require name == name\n            message $strings.project.name")]
    [InlineData("at >= now message $strings.project.name")]
    public void should_refuse_the_plan_and_locate_the_placeholder_in_each_locale(string rule)
    {
        var source = Source
            .Replace("        validate\n", "        at DateTime\n        validate\n", StringComparison.Ordinal)
            .Replace("name not empty message $strings.project.name", rule, StringComparison.Ordinal);
        var strings = new Dictionary<string, string>
        {
            ["projects.en.strings"] = "project.name = \"Don''t use '{braces}' at {number} or {name}\"\nshared.required = \"Required\"\n",
            ["projects.nb.strings"] = "project.name = \"Bruk {number} eller {name}\"\n"
        };
        _plan = Plan(strings, source: source);

        _plan.Artifacts.ShouldBeEmpty();
        var errors = Errors(_plan, "STAGE-ESM-090");
        errors.Length.ShouldEqual(2);
        errors.All(error => error.Contains("'project.name'", StringComparison.Ordinal) && error.Contains("'{number}'", StringComparison.Ordinal)).ShouldBeTrue();
        errors.Single(error => error.Contains("'en'", StringComparison.Ordinal)).ShouldContain("position 25");
        errors.Single(error => error.Contains("'nb'", StringComparison.Ordinal)).ShouldContain("position 5");
    }
}
