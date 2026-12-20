// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Scene.Model.Elements;
using Cratis.Screenplay;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Scene.for_StageSceneConversion;

public class when_converting_a_table_search : Specification
{
    const string Source = """
        concept BookTitle : String
        module Catalog
          feature Browsing
            slice StateView Browse
              readmodel Book
                id String key
                title BookTitle
                author String
              query SearchBooks => Book[]
                filter search String optional matching title contains search or author contains search
              screen Books
                title "Books"
                data SearchBooks
                table Book
                  search sets SearchBooks.search label "Find a book"
                  column title
                  column author
        """;

    [Fact]
    public void should_carry_the_query_argument_fields_and_label_on_the_table()
    {
        var parsed = new ScreenplayCompiler().Parse(Source);
        var scene = StageSceneConversion.Visit(parsed.Value!);

        var tables = scene.Screens.SelectMany(screen => screen.SlotContent.Values.SelectMany(elements => elements)).SelectMany(Flatten)
            .OfType<ExternalComponent>().Where(component => component.ComponentName == "core:table").ToArray();

        var search = JsonSerializer.SerializeToElement(tables.Single().Properties["search"]);
        search.GetProperty("query").GetString().ShouldEqual("SearchBooks");
        search.GetProperty("argument").GetString().ShouldEqual("search");
        search.GetProperty("label").GetString().ShouldEqual("Find a book");
        search.GetProperty("fields").EnumerateArray().Count().ShouldEqual(2);
    }

    static IEnumerable<SceneElement> Flatten(SceneElement element) => element switch
    {
        ExternalComponent component => [component, .. component.Slots.Values.SelectMany(children => children).SelectMany(Flatten)],
        _ => [element]
    };
}
