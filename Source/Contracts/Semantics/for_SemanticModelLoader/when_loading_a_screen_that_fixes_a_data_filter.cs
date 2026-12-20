// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader;

// The binder defers inline screens; Stage admits them when a screen fixes a data filter, so the filter reaches the model it renders from (Cratis/Stage#1295).
public class when_loading_a_screen_that_fixes_a_data_filter : given.a_folder_with_a_filtered_screen
{
    protected override string Filter => "          filter class = \"Active\"";

    async Task Because() => _result = await SemanticModelLoader.LoadAsync(_root, [], null, "Work");

    [Fact] void should_load_the_model() => _result.Success.ShouldBeTrue();
    [Fact] void should_carry_the_fixed_filter_on_the_screen_data() => _result.Loaded!.Model.Application.Modules.Single().Features.Single().Slices.Single().Screens.Single().Data.Single().Filters.Length.ShouldEqual(1);
}
