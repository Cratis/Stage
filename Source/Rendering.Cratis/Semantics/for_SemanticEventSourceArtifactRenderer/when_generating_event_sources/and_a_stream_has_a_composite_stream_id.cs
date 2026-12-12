// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateChangeArtifactRenderer.given;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticEventSourceArtifactRenderer.when_generating_event_sources;

public class and_a_stream_has_a_composite_stream_id : a_routed_command
{
    CSharpCompilation _compilation = null!;

    void Establish()
    {
        var uuid = _command.Properties[0];
        var month = _command.Properties[1];
        var text = SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Text);
        var stream = _source.Streams[0] with
        {
            StreamKind = "Z|Transactions%",
            StreamIdType = null,
            StreamIdParts = [new("account", uuid.Type), new("month", month.Type), new("la|bel%", text)]
        };
        var archive = new SemanticEventStream(SemanticId.Create(SemanticKind.EventStream, "archive"), "Archive", "Archived")
        {
            StreamIdParts = [new("period", text), new("year", month.Type)]
        };
        _source = _source with { SourceKind = "Stored|Account%", Streams = [stream, archive] };
        _command = _command with
        {
            Route = _command.Route with
            {
                StreamId = null,
                StreamIdParts =
                [
                    new("account", SemanticExpression.Property(SemanticExpressionRootKind.Command, uuid.Id)),
                    new("month", _command.Route.StreamId),
                    new("la|bel%", SemanticExpression.FromValue(SemanticValue.Text("a|b%")))
                ]
            }
        };
    }

    void Because()
    {
        Plan();
        _compilation = RenderedOutput.CreateCompilation(Files());
    }

    [Fact] void should_emit_one_part_names_file() => Assert.Equal("EventSources/AccountEventSource.StreamIdParts.cs", Assert.Single(_plan.Artifacts, artifact => artifact.RelativePath.EndsWith(".StreamIdParts.cs", StringComparison.Ordinal)).RelativePath);
    [Fact] void should_leave_assembly_metadata_out_of_the_definition() => Text(_plan.Artifacts.Single(artifact => artifact.RelativePath == "EventSources/AccountEventSource.cs")).ShouldNotContain("assembly:");
    [Fact] void should_compile() => _compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).ShouldBeEmpty();

    [Fact]
    void should_carry_the_escaped_part_names_in_stored_stream_order()
    {
        var attributes = _compilation.Assembly.GetAttributes().Where(attribute =>
            attribute.AttributeClass?.ToDisplayString() == "System.Reflection.AssemblyMetadataAttribute" &&
            string.Equals(attribute.ConstructorArguments[0].Value as string, "Cratis.Screenplay.StreamIdParts", StringComparison.Ordinal));
        attributes.Select(attribute => attribute.ConstructorArguments[1].Value as string).ShouldEqual(
            ["Stored%7CAccount%25|Archived|period|year", "Stored%7CAccount%25|Z%7CTransactions%25|account|month|la%7Cbel%25"]);
    }

    [Fact]
    void should_list_the_parts_in_composite_argument_order() =>
        _code.ShouldContain("StreamIds.Composite(StreamIds.Uuid(AccountId.Value), streamIdPart1, \"a|b%\")");
}
