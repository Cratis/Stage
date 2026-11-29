// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Xunit;

namespace Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader;

public class when_loading_a_physical_origin : given.a_source_tree
{
    LoadedSemanticModel _loaded = null!;

    async Task Because()
    {
        await File.WriteAllTextAsync(Path.Combine(_root, "Other.play"), "concept Other : String");
        _loaded = await SemanticModelLoader.LoadFromPathAsync(_root);
    }

    [Fact] void should_use_the_physical_root() => Assert.Equal(_root, _loaded.SourceOrigin!.Value.Root);
    [Fact] void should_keep_documents_even_without_bodies() => Assert.Equal(["Other.play", "nested/source.play"], _loaded.SourceOrigin!.Value.Documents.Values.Order(StringComparer.Ordinal));
}
#endif
