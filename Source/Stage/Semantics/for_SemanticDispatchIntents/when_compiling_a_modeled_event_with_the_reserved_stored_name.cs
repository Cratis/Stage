// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticDispatchIntents;

public class when_compiling_a_modeled_event_with_the_reserved_stored_name : Specification
{
    SemanticDocumentSet _documents = null!;
    CompilationResult<SemanticCompilation> _compilation = null!;

    void Establish()
    {
        var source = $$"""
            module Projects
              feature Registration
                slice StateChange RegisterProject
                  event ProjectRegistered
                    id "{{SemanticDispatchIntents.EventTypeId}}"
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Projects"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("project-model"), "project-model", "RegisterProject.play", source);
        _documents = SemanticDocumentSet.Create([document], catalog);
    }

    void Because() => _compilation = new SemanticModelCompiler().Compile("Projects", _documents);

    [Fact]
    void should_refuse_the_stored_name_at_compilation()
    {
        _compilation.Success.ShouldBeFalse();
        _compilation.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.Code).ShouldEqual([DiagnosticCodes.InvalidEventId]);
    }
}
