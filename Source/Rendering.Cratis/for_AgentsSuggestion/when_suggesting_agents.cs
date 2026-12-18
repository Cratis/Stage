// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_AgentsSuggestion;

public class when_suggesting_agents : given.a_model_with_queries_and_commands
{
    CratisPlanResult _without = null!;
    CratisPlanResult _with = null!;

    string Message => Suggestion(_with).Message;

    void Because()
    {
        _without = Plan(Loaded);
        _with = Plan(Loaded, suggest: true);
    }

    [Fact] void should_add_one_information_diagnostic() => Suggestion(_with).Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Information);
    [Fact] void should_list_only_queries() => Assert.DoesNotContain(Message.Split('\n'), line => line.TrimStart().StartsWith("command ", StringComparison.Ordinal) || line.Contains("AddBook", StringComparison.Ordinal));
    [Fact]
    void should_use_read_scope_and_personal_tokens() =>
        (Message.Split('\n').Contains("  tokens personal") && Message.Split('\n').Count(line => line == "    scope read") == QueryLines(Message).Count()).ShouldBeTrue();
    [Fact] void should_use_the_bare_name_when_unique() => QueryLines(Message).ShouldContain("  query AllBooks");
    [Fact] void should_qualify_the_first_ambiguous_name() => QueryLines(Message).ShouldContain("  query Library.Members.Borrowers.Overview");
    [Fact] void should_qualify_the_second_ambiguous_name() => QueryLines(Message).ShouldContain("  query Library.Members.Readers.Overview");
    [Fact]
    void should_order_queries_by_qualified_name() => QueryLines(Message).SequenceEqual([
        "  query AllBooks",
        "  query Library.Members.Borrowers.Overview",
        "  query DirectoryMembers",
        "  query Library.Members.History.Reading.RecentBooks",
        "  query Library.Members.Readers.Overview"
    ]).ShouldBeTrue();
    [Fact]
    void should_keep_the_artifacts_unchanged() =>
        (_without.Success && _with.Success && !_without.Artifacts.IsEmpty && _with.Artifacts.Length == _without.Artifacts.Length &&
            _with.Artifacts.Zip(_without.Artifacts).All(pair => pair.First.RelativePath == pair.Second.RelativePath && pair.First.Bytes.AsSpan().SequenceEqual(pair.Second.Bytes.AsSpan()))).ShouldBeTrue();
    [Fact] void should_keep_the_digest_unchanged() => (_with.Digest, _with.Plan!.Digest).ShouldEqual((_without.Digest, _without.Plan!.Digest));
    [Fact] void should_not_add_the_suggestion_to_the_underlying_plan() => _with.Plan!.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldNotContain(SuggestionCode);
}
