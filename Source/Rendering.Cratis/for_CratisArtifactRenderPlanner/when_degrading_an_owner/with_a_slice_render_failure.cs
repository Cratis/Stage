// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner;

public class with_a_slice_render_failure
{
    [Fact] void should_keep_rejected_inline_code_as_a_whole_render_refusal() => Assert.False(CratisArtifactRenderPlanner.IsOwnerScoped(new InlineCodeRejected([new("STAGE-INLINE-INTEGRITY", "The authored body escapes its generated member boundary.")])));
    [Fact] void should_keep_an_unowned_unsupported_variant_as_a_whole_render_refusal() => Assert.False(CratisArtifactRenderPlanner.IsOwnerScoped(UnsupportedSemanticRendering.For("reaction body", "The reaction handler does not compile in its rendered reactor.")));
    [Fact] void should_render_around_an_unprovable_import() => Assert.True(CratisArtifactRenderPlanner.IsOwnerScoped(new CSharpImportRejected("A member named 'nameof' prevents proving the generated nameof binding.")));
}
