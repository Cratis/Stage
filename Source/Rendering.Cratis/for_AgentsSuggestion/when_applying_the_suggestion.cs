// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_AgentsSuggestion;

public class when_applying_the_suggestion : given.a_model_with_queries_and_commands
{
    CratisPlanResult _with = null!;
    LoadedSemanticModel _applied = null!;
    CratisPlanResult _replanned = null!;

    void Establish() => _with = Plan(Loaded, suggest: true);

    async Task Because()
    {
        var message = Suggestion(_with).Message;
        await File.AppendAllTextAsync(SourcePath, message[message.IndexOf("\nagents\n", StringComparison.Ordinal)..]);
        _applied = await Load();
        _replanned = Plan(_applied, suggest: true);
    }

    [Fact]
    void should_load_without_agent_errors_or_a_count_warning() =>
        _applied.Diagnostics.Where(diagnostic => diagnostic.Code == "PLAY1167" ||
            (diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.Code.StartsWith("PLAY09", StringComparison.Ordinal))).ShouldBeEmpty();
    [Fact]
    void should_bind_exactly_the_read_only_queries() =>
        _applied.Model.Application.Agents!.Operations
            .SequenceEqual(ExpectedQueries().Select(query => new SemanticAgentOperation(SemanticAgentOperationKind.Query, query.Id, SemanticAgentScope.Read, query.Description)))
            .ShouldBeTrue();
    [Fact] void should_not_suggest_agents_again() => _replanned.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldNotContain(SuggestionCode);

    (SemanticId Id, string Description)[] ExpectedQueries()
    {
        var application = _applied.Model.Application;
        var features = application.Modules.Single().Features;
        var catalog = features.Single(feature => feature.Name == "Catalog");
        var members = features.Single(feature => feature.Name == "Members");
        return [
            (catalog.Slices.Single(slice => slice.Name == "Books").Queries.Single().Id, "Read all books."),
            (members.Slices.Single(slice => slice.Name == "Borrowers").Queries.Single().Id, "Read overview."),
            (application.GraphQueries.Single().Id!.Value, "Read directory members."),
            (members.Features.Single().Slices.Single().Queries.Single().Id, "Read recent books."),
            (members.Slices.Single(slice => slice.Name == "Readers").Queries.Single().Id, "Read overview.")
        ];
    }
}
