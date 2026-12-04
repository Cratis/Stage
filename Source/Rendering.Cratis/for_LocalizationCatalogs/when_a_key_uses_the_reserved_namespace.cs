// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_key_uses_the_reserved_namespace : given.a_localized_model
{
    string[] _errors = [];

    void Because()
    {
        _plan = Plan(new Dictionary<string, string> { ["projects.en.strings"] = English + "overrides.save = \"Save\"\n" });
        _errors = Errors(_plan, "STAGE-ESM-084");
    }

    [Fact] void should_fail_without_artifacts() => _plan.Artifacts.ShouldBeEmpty();
    [Fact] void should_report_it_once() => _errors.Length.ShouldEqual(1);
    [Fact] void should_name_the_key() => _errors[0].ShouldContain("'overrides.save'");
}
