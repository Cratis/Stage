// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Scene.for_StageSceneConversion;

public class when_converting_a_screen_with_directives_beside_its_template : Specification
{
    const string Source = """
        module Catalog
          feature Browsing
            slice StateView Browse
              readmodel Book
                id String key
                name String
              query AllBooks => Book[]
              screen Books
                title "Books"
                title "All books"
                template FilteredList
                  main
                    data Book[] via query AllBooks
                    table Book
                      column name
        """;

    Exception _error = null!;

    void Because() => _error = Catch.Exception(() => StageSceneConversion.Visit(new ScreenplayCompiler().Parse(Source).Value!));

    [Fact] void should_refuse_it_as_unsupported_ui_syntax() => _error.ShouldBeOfExactType<UnsupportedUiSyntax>();
    [Fact] void should_name_the_title_the_template_and_the_screen() => ((UnsupportedUiSyntax)_error).Member.ShouldEqual("title beside template FilteredList in screen Books");
    [Fact] void should_point_at_the_second_title() => ((UnsupportedUiSyntax)_error).Location.Line.ShouldEqual(10);
}
