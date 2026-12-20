// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.CodeGeneration.for_CSharpBodyBindings;

public class when_selecting_event_locals : Specification
{
    static readonly string[] Properties = ["Title", "Class", "Amount"];
    static readonly (string, string)[] BothBindings = [("Title", "Title"), ("title", "Title")];

    [Fact]
    void should_alias_a_referenced_camel_case_name() =>
        CSharpBodyBindings.EventLocals("return [new Notify(title)];", Properties).Single().ShouldEqual(("title", "Title"));

    [Fact]
    void should_keep_the_pascal_case_binding() =>
        CSharpBodyBindings.EventLocals("return [new Notify(Title)];", Properties).Single().ShouldEqual(("Title", "Title"));

    [Fact]
    void should_emit_both_when_both_are_referenced() =>
        Assert.Equal(BothBindings, CSharpBodyBindings.EventLocals("return [new Notify(Title, title)];", Properties));

    [Theory]
    [InlineData("var title = \"x\"; return [new Notify(title)];")]
    [InlineData("foreach (var title in list) { } return null;")]
    [InlineData("return [.. list.Select(title => title)];")]
    void should_not_alias_a_name_the_body_declares(string body) =>
        CSharpBodyBindings.EventLocals(body, Properties).Any(local => local.Local == "title").ShouldBeFalse();

    [Fact]
    void should_escape_a_keyword_alias() =>
        CSharpBodyBindings.EventLocals("return [new Notify(@class)];", Properties).Single().ShouldEqual(("@class", "Class"));

    [Fact]
    void should_not_alias_a_member_of_another_object() =>
        CSharpBodyBindings.EventLocals("return [new Notify(other.title)];", Properties).Count.ShouldEqual(0);

    [Fact]
    void should_not_alias_the_event_or_context_parameters() =>
        CSharpBodyBindings.EventLocals("return context is null ? null : [new Notify(@event.Title)];", ["Event", "Context", "Title"]).Count.ShouldEqual(0);

    [Fact]
    void should_bind_nothing_when_the_body_reads_the_event() =>
        CSharpBodyBindings.EventLocals("return [new Notify(@event.Title)];", Properties).Count.ShouldEqual(0);
}
