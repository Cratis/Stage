// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Scene.for_StageSceneConversion;

public class when_converting_a_screen_whose_title_beside_its_template_has_no_data : Specification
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
                title "Books" from data Missing.name
                template FilteredList
                  main
                    data Book[] via query AllBooks
                    table Book
                      column name
        """;

    Exception _error = null!;

    void Because() => _error = Catch.Exception(() => StageSceneConversion.Visit(new ScreenplayCompiler().Parse(Source).Value!));

    [Fact] void should_refuse_it_as_unsupported_ui_syntax() => _error.ShouldBeOfExactType<UnsupportedUiSyntax>();
    [Fact] void should_say_that_the_title_has_no_single_data_source() => ((UnsupportedUiSyntax)_error).Member.ShouldEqual("title without a single data source beside a template");
    [Fact] void should_point_at_the_title() => ((UnsupportedUiSyntax)_error).Location.Line.ShouldEqual(9);
}
