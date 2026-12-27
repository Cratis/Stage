// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Screenplay.for_CallerUserNameSyntaxAdmission;

// The legacy engine evaluates no policy, so a model it loads must not rely on one Stage cannot check.
public class when_a_policy_compares_with_the_caller : Specification
{
    [Theory]
    [InlineData("recorded.author == CALLER")]
    [InlineData("not (recorded.author == CALLER)")]
    [InlineData("recorded.author == \"editor\" or recorded.author == CALLER")]
    [InlineData("claim \"owner\" matches CALLER")]
    [InlineData("not claim \"owner\" matches CALLER")]
    public void should_refuse_only_the_user_name(string requirement)
    {
        var refusal = Catch.Exception(() => Load(requirement, "$identity.userName"));

        refusal.ShouldBeOfExactType<InvalidEventModel>();
        refusal.Message.ShouldContain("STAGE-ESM-016");
        refusal.Message.ShouldContain("$identity.userName");
        refusal.Message.ShouldContain("legacy eventmodel");
        Catch.Exception(() => Load(requirement, "$identity.id")).ShouldBeNull();
    }

    [Theory]
    [InlineData("$context.identity.userName")]
    [InlineData("$context.causedBy.userName")]
    [InlineData("$causedBy.userName")]
    public void should_refuse_every_spelling_of_the_user_name(string caller)
    {
        var refusal = Catch.Exception(() => Load("claim \"owner\" matches CALLER", caller));

        refusal.ShouldBeOfExactType<InvalidEventModel>();
        refusal.Message.ShouldContain("STAGE-ESM-016");
    }

    static EventModel Load(string requirement, string caller) => EventModelLoader.LoadFromSource($"""
        policy IsAuthor
          reads Note as recorded by noteId
          require authenticated and ({requirement.Replace("CALLER", caller, StringComparison.Ordinal)})
        module Billing
          feature Invoices
            slice StateChange AddingNotes
              command AddNote
                authorize IsAuthor
                noteId String identifier
                author String
                produces NoteRequested
                  for noteId
                  author = author
              event NoteRequested
                author String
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
                authorize IsAuthor
        """);
}
