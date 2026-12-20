// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_translation_catalog_paths_collide : given.a_localized_model
{
    const string UppercaseCatalog = "locales/nb-NO/Project.json";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    void should_block_case_distinct_namespaces_only_when_they_require_separate_files(bool bothTranslated)
    {
        var strings = Strings();
        strings["projects.en.strings"] += "Project.save = \"Save project\"\n";
        if (bothTranslated) strings["projects.nb-no.strings"] += "Project.save = \"Lagre prosjekt\"\n";
        var plan = Plan(strings);

        if (!bothTranslated)
        {
            plan.Success.ShouldBeTrue();
            Catalogs(plan).Keys.ShouldNotContain(UppercaseCatalog);
            return;
        }

        plan.Success.ShouldBeFalse();
        plan.Artifacts.ShouldBeEmpty();
        var error = Assert.Single(Errors(plan, "STAGE-ESM-087"));
        error.ShouldContain(UppercaseCatalog);
        error.ShouldContain("locales/nb-NO/project.json");
    }
}
