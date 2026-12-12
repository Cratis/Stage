// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateChangeArtifactRenderer.given;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticEventSourceIdentityTypesRenderer.when_rendering_identity_types;

public class and_a_source_declares_no_identity_types : a_routed_command
{
    void Establish()
    {
        _source = _source with { IdentifierType = null, Streams = [_source.Streams[0] with { StreamIdType = null }] };
        _command = _command with { Route = _command.Route with { StreamId = null } };
    }

    void Because() => Plan();

    [Fact]
    void should_not_emit_a_companion_file() =>
        Assert.DoesNotContain(_plan.Artifacts, artifact => artifact.RelativePath.EndsWith(".IdentityTypes.cs", StringComparison.Ordinal));

    [Fact]
    void should_not_emit_stream_id_type_metadata()
    {
        var compilation = RenderedOutput.CreateCompilation(Files());
        var metadataType = compilation.GetTypeByMetadataName("System.Reflection.AssemblyMetadataAttribute");
        Assert.DoesNotContain(compilation.Assembly.GetAttributes(), attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, metadataType) &&
            string.Equals(attribute.ConstructorArguments[0].Value as string, "Cratis.Screenplay.StreamIdType", StringComparison.Ordinal));
    }
}
