// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader;

// A model whose screens fix no filter is left as compiled: screens stay deferred, so it renders exactly as it did before (Cratis/Stage#1295).
public class when_loading_a_screen_that_fixes_no_data_filter : given.a_folder_with_a_filtered_screen
{
    protected override string Filter => string.Empty;

    async Task Because() => _result = await SemanticModelLoader.LoadAsync(_root, [], null, "Work");

    [Fact] void should_load_the_model() => _result.Success.ShouldBeTrue();
    [Fact] void should_leave_the_screens_deferred() => _result.Loaded!.Model.Application.Modules.Single().Features.Single().Slices.Single().Screens.Length.ShouldEqual(0);
}
