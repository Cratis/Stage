// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_rendering_the_frontend_of_an_application_with_one_language : given.a_localized_model
{
    ArtifactRenderPlan _unlocalized = null!;

    void Establish() => _unlocalized = Plan(null, source: Source.Replace("$strings.project.name", "\"Required\"", StringComparison.Ordinal).Replace("$strings.shared.required", "\"Required\"", StringComparison.Ordinal));

    void Because() => _plan = Plan(new Dictionary<string, string> { ["projects.en.strings"] = English });

    [Fact] void should_plan_successfully() => _plan.Success.ShouldBeTrue();
    [Fact] void should_keep_the_entry_point_of_the_scaffold() => Frontend(_plan, ".frontend/main.tsx").ShouldEqual(Frontend(_unlocalized, ".frontend/main.tsx"));
    [Fact] void should_keep_the_package_manifest_of_the_scaffold() => Frontend(_plan, "package.json").ShouldEqual(Frontend(_unlocalized, "package.json"));
    [Fact] void should_not_install_a_language_pack() => Frontend(_plan, "package.json").ShouldNotContain(".locale.");
}
