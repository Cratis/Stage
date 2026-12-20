// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_two_keys_map_to_one_message_id : given.a_localized_model
{
    string[] _errors = [];

    void Because()
    {
        _plan = Plan(new Dictionary<string, string> { ["projects.en.strings"] = English + "common.title = \"Projects\"\n" });
        _errors = Errors(_plan, "STAGE-ESM-083");
    }

    [Fact] void should_fail_without_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact] void should_report_it_once() => _errors.Length.ShouldEqual(1);
    [Fact] void should_name_both_keys() => (_errors[0].Contains("'title'", StringComparison.Ordinal) && _errors[0].Contains("'common.title'", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_name_the_message_id() => _errors[0].ShouldContain("app.common.title");
}
