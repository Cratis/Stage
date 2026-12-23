// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Model.Outlets;
using Cratis.Screenplay;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Scene.for_StageSceneConversion;

public class when_converting_outlet_filters : Specification
{
    const string Source = """
        concept Category : Enum
          rope = 1
          helmet = 2
        module Catalog
          screen template ListPage
            category List
            fits slot content
            header
            main
            outlet filters of filters in header
          feature Gear
            outlet filters extends
              filter category title "Category" sets GearCatalog.category
              filter name title "Name" sets GearCatalog.name
            slice StateView Browse
              readmodel CatalogItem
                id String key
                name String
              query GearCatalog => CatalogItem[]
                filter category Category optional
                filter name String optional
              screen Gear
                template ListPage
        """;

    IReadOnlyDictionary<string, FilterControl?> _controls = null!;

    void Establish()
    {
        var parsed = new ScreenplayCompiler().Parse(Source);
        var scene = StageSceneConversion.Visit(parsed.Value!);
        _controls = StageOutletChains.Resolve(scene, "Gear", "filters").Items
            .Select(entry => entry.Item)
            .OfType<OutletFilter>()
            .ToDictionary(filter => filter.Id, filter => filter.Control);
    }

    [Fact] void should_make_the_enumeration_filter_a_choice() => _controls["category"].ShouldEqual(FilterControl.Choice);
    [Fact] void should_leave_the_text_filter_as_it_is() => _controls["name"].ShouldBeNull();
}
