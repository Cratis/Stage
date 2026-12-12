// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateChangeArtifactRenderer.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticEventSourceArtifactRenderer.when_generating_event_sources;

public class and_no_stream_has_a_composite_stream_id : a_routed_command
{
    void Because() => Plan();

    [Fact] void should_not_emit_a_part_names_file() => Assert.DoesNotContain(_plan.Artifacts, artifact => artifact.RelativePath.EndsWith(".StreamIdParts.cs", StringComparison.Ordinal));

    [Fact]
    void should_carry_no_part_names_metadata() => Assert.DoesNotContain(RenderedOutput.CreateCompilation(Files()).Assembly.GetAttributes(), attribute =>
        attribute.AttributeClass?.ToDisplayString() == "System.Reflection.AssemblyMetadataAttribute" &&
        string.Equals(attribute.ConstructorArguments[0].Value as string, "Cratis.Screenplay.StreamIdParts", StringComparison.Ordinal));
}
