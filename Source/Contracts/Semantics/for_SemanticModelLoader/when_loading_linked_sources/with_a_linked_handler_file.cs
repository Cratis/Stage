// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader.given;

namespace Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader.when_loading_linked_sources;

public class with_a_linked_handler_file : a_source_with_a_handler_file
{
    async Task Because()
    {
        var target = Path.Combine(_root, "Real.cs");
        await File.WriteAllTextAsync(target, "return new LateFeeApplied(10);");
        File.CreateSymbolicLink(Path.Combine(_root, "Linked.cs"), target);
        await LoadWithHandlerFile("Linked.cs");
    }

    [Fact] void should_say_that_the_file_is_a_link() => ShouldFailBecause("PLAY0431", "'Linked.cs' crosses a symbolic link");
}
#endif
