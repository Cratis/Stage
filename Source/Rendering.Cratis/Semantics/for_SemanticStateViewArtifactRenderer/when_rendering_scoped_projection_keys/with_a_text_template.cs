// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateViewArtifactRenderer.when_rendering_scoped_projection_keys;

public class with_a_text_template : Specification
{
    const string Source = """
        module Contacts
          feature Registration
            slice StateChange Register
              command Register
                id Uuid identifier
                firstName String
                produces Registered
                  for id
                  firstName = firstName
              event Registered
                firstName String
            slice StateView Browse
              readmodel Contact
                id Uuid key
                label String
                actor String
              projection Contacts => Contact
                from Registered
                  set once label = `Contact: ${firstName}`
                  actor = `${$causedBy.name}`
        """;

    ArtifactRenderPlan _plan = null!;

    void Establish()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Contacts"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("contacts"), "contacts", "Contacts.play", Source);
        var compilation = new SemanticModelCompiler().Compile("Contacts", SemanticDocumentSet.Create([document], catalog));
        compilation.Success.ShouldBeTrue();
        var model = compilation.Value.Model;
        var execution = SemanticExecutionPlan.Compile(model);
        execution.Success.ShouldBeTrue();
        _plan = CratisRendering.Plan(model, execution.Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("Contacts", "Contacts"));
    }

    [Fact]
    void should_emit_a_compilable_projection()
    {
        Assert.True(_plan.Success, string.Join(Environment.NewLine, _plan.Diagnostics));
        var sources = _plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs")
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))).ToArray();
        Assert.NotNull(RenderedOutput.Load(sources));
    }
}
#endif
