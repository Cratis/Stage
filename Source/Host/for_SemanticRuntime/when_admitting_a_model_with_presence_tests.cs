// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime;

// ESM v88 also carries members of the versions before it that Stage refuses. Admitting the version must not admit those members.
public class when_admitting_a_model_with_presence_tests : Specification
{
    const string Command = "command";
    const string Query = "query";
    const string Narrowing = "narrow";

    [Theory]
    [InlineData(Command, "recorded.author == CALLER")]
    [InlineData(Command, "not (recorded.author == CALLER)")]
    [InlineData(Command, "recorded.author == \"editor\" or recorded.author == CALLER")]
    [InlineData(Query, "recorded.author == CALLER")]
    [InlineData(Query, "not (recorded.author == CALLER)")]
    [InlineData(Query, "recorded.author == \"editor\" or recorded.author == CALLER")]
    [InlineData(Narrowing, "recorded.author == CALLER")]
    [InlineData(Narrowing, "not (recorded.author == CALLER)")]
    [InlineData(Narrowing, "recorded.author == \"editor\" or recorded.author == CALLER")]
    public void should_block_a_policy_that_uses_the_callers_user_name(string operation, string requirement)
    {
        Blocking(operation, requirement.Replace("CALLER", "$identity.userName", StringComparison.Ordinal))
            .Any(details => details.Contains("STAGE-ESM-016", StringComparison.Ordinal) && details.Contains("$identity.userName", StringComparison.Ordinal) && details.Contains("#1547", StringComparison.Ordinal)).ShouldBeTrue();
        Blocking(operation, requirement.Replace("CALLER", "$identity.id", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public void should_block_a_time_of_day() =>
        Blocking(Query, "recorded.author == $identity.id", "Time").Any(details => details.Contains("STAGE-ESM-016", StringComparison.Ordinal) && details.Contains("Time", StringComparison.Ordinal)).ShouldBeTrue();

    static string[] Blocking(string operation, string requirement, string noted = "String")
    {
        string Authorize(string candidate) => candidate == operation ? "authorize IsAuthor" : string.Empty;

        var plan = compiled_plan.From($$"""
            policy IsAuthor
              reads Note as recorded by noteId
              require authenticated and ({{requirement}})
            module Billing
              feature Invoices
                slice StateChange AddingNotes
                  command AddNote
                    {{Authorize(Command)}}
                    noteId String identifier
                    author String
                    noted {{noted}} optional
                    produces NoteRequested
                      for noteId
                      author = author
                    produces when noted != null
                      NoteRecorded
                        for noteId
                        noted = noted
                  event NoteRequested
                    author String
                  event NoteRecorded
                    noted {{noted}}
                slice StateView Notes
                  readmodel Note
                    noteId String key
                    author String
                  projection BuildNote => Note
                    from NoteRequested
                      noteId = $eventSourceId
                      author = author
                  query NoteById => Note?
                    by noteId String
                    {{Authorize(Query)}}
                  query AllNotes => Note[]
                    {{(operation == Narrowing ? "narrow IsAuthor" : string.Empty)}}
            """);
        plan.Model.SemanticVersion.ShouldEqual(SemanticVersion.V88);
        return [.. new SemanticRuntimeAdmission(plan).Blocking.Select(entry => entry.Details ?? string.Empty)];
    }
}
