// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_rendering_the_frontend_of_an_application_with_two_languages : given.a_localized_model
{
    string _main = string.Empty;
    JsonElement _dependencies;

    void Because()
    {
        _plan = Plan(Strings());
        _main = Frontend(_plan, ".frontend/main.tsx");
        _dependencies = JsonElement.Parse(Frontend(_plan, "package.json")).GetProperty("dependencies");
    }

    [Fact] void should_plan_successfully() => _plan.Success.ShouldBeTrue();
    [Fact] void should_show_components_text_in_the_language_of_the_arc_root() => _main.ShouldContain("<Arc locale={locale}>\n            <StageLocalizedComponents>\n");
    [Fact] void should_close_the_provider_inside_the_arc_root() => _main.ShouldContain("</StageLocalizedComponents>\n        </Arc>\n");
    [Fact] void should_import_the_provider_from_the_runtime() => _main.ShouldContain("    StageLocalizedComponents,\n");
    [Fact] void should_not_mount_the_provider_that_stays_english() => _main.ShouldNotContain("CratisComponentsProvider");
    [Fact] void should_install_the_arc_pack_of_the_language_at_the_arc_version() => _dependencies.GetProperty("@cratis/arc.locale.nb").GetString().ShouldEqual(_dependencies.GetProperty("@cratis/arc").GetString());
    [Fact] void should_install_the_components_pack_of_the_language_at_the_components_version() => _dependencies.GetProperty("@cratis/components.locale.nb").GetString().ShouldEqual(_dependencies.GetProperty("@cratis/components").GetString());
    [Fact] void should_not_install_a_pack_for_english() => _dependencies.EnumerateObject().Count(package => package.Name.Contains(".locale.", StringComparison.Ordinal)).ShouldEqual(2);
    [Fact] void should_keep_the_dependencies_in_order() => _dependencies.EnumerateObject().Select(package => package.Name).ShouldEqual(_dependencies.EnumerateObject().Select(package => package.Name).Order(StringComparer.Ordinal));
}
