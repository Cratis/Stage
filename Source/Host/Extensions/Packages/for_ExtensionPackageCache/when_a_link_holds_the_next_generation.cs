// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache;

public class when_a_link_holds_the_next_generation : a_cache
{
    void Establish()
    {
        Store(1);
        Directory.CreateSymbolicLink(Generation(1), _outside);
    }

    void Because() => Store(2);

    [Fact] void should_publish_the_new_artifact() => _cache.TryRead(_digest)!.Parts[Part].ShouldEqual([2]);
    [Fact] void should_not_write_to_the_link_target() => Directory.EnumerateFileSystemEntries(_outside).ShouldBeEmpty();
}
