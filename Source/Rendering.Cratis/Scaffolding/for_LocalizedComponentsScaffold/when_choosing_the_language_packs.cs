// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Scaffolding.for_LocalizedComponentsScaffold;

public class when_choosing_the_language_packs : Specification
{
    [Theory]
    [InlineData("en,nb", "nb")]
    [InlineData("en,nb-NO", "nb")]
    [InlineData("en,nb-no", "nb")]
    [InlineData("nb,nb-NO", "nb")]
    [InlineData("en,nob", "nb")]
    [InlineData("en,en-GB", "")]
    [InlineData("en,nn", "")]
    [InlineData("en,nbx", "")]
    public void should_take_the_published_pack_each_language_falls_back_to(string languages, string packs) =>
        string.Join(',', LocalizedComponentsScaffold.Packs(languages.Split(','))).ShouldEqual(packs);
}
