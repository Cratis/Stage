// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_AgentsSuggestion;

public class when_more_than_twenty_queries_are_suggestible : given.a_model_with_queries_and_commands
{
    string _message = null!;

    protected override string Source => CommandOnly + "\n  feature Listings\n" + string.Join('\n', Enumerable.Range(1, 22).Select(number => $"""
            slice StateView Listing{number:00}
              readmodel ListingEntry{number:00}
                bookId Uuid key
              query AllBooks{number:00} => ListingEntry{number:00}[]
        """));

    void Because() => _message = Suggestion(Plan(Loaded, suggest: true)).Message;

    [Fact] void should_suggest_twenty() => QueryLines(_message).Count().ShouldEqual(20);
    [Fact] void should_say_how_many_were_left_out() => _message.ShouldContain("2 more queries were left out");
}
