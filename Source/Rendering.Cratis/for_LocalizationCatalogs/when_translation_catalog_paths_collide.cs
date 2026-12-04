// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_translation_catalog_paths_collide : given.a_localized_model
{
    const string AdditionalMessage = "Project.save = \"Save project\"\n";
    Dictionary<string, string> _strings = [];

    void Establish()
    {
        _strings = Strings();
        _strings["projects.en.strings"] += AdditionalMessage;
    }

    [Fact] void should_refuse_the_plan_and_name_both_paths()
    {
        _strings["projects.nb-no.strings"] += "Project.save = \"Lagre prosjekt\"\n";
        _plan = Plan(_strings);

        _plan.Success.ShouldBeFalse();
        _plan.Artifacts.ShouldBeEmpty();
        var error = Assert.Single(Errors(_plan, "STAGE-ESM-087"));
        error.ShouldContain("locales/nb-NO/Project.json");
        error.ShouldContain("locales/nb-NO/project.json");
    }

    [Fact] void should_allow_case_distinct_namespaces_that_do_not_require_separate_files()
    {
        _plan = Plan(_strings);

        _plan.Success.ShouldBeTrue();
        Catalogs(_plan).Keys.ShouldNotContain("locales/nb-NO/Project.json");
    }
}
