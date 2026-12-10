// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_an_authored_read_refusal : Specification
{
    SemanticExecutionPlan _plan = null!;
    SemanticSpecificationRunRecord _result = null!;

    void Establish()
    {
        const string source = """
            command reads protected
            module Storage
              feature Decisions
                slice StateChange Use
                  event Taken
                  command Consume
                    id String identifier
                    reads Current message "The source item is no longer available."
                    produces Taken
                      for id
                  specification MissingFromEmpty
                    when Consume
                      id = "missing"
                    then error "The source item is no longer available."
                slice StateView Items
                  event Stored
                    name String
                  readmodel Current
                    id String key
                    name String
                  projection BuildCurrent => Current
                    from Stored
                      id = $eventSourceId
                      name = name
                    remove with Taken
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Storage"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("storage"), "storage", "Storage.play", source);
        var compilation = new SemanticModelCompiler().Compile("Storage", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join('\n', compilation.Diagnostics));
        _plan = SemanticExecutionPlan.Compile(compilation.Value.Model).Plan;
    }

    async Task Because()
    {
        var specification = _plan.Specifications.Values.Single(candidate => candidate.Name == "MissingFromEmpty");
        var report = await new SemanticSpecificationExecutor().Run(_plan, new([specification.Id]), new());
        _result = report.Results.Single();
    }

    [Fact] void should_match_the_authored_refusal() => _result.Outcome.ShouldEqual(SemanticSpecificationOutcome.Passed);
    [Fact] void should_not_append_any_facts() => _result.Trace!.Facts.Count.ShouldEqual(0);
}
