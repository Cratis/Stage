// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache;

public class when_publishing_newer_generations : a_cache
{
    void Establish()
    {
        Store(1);
        var outsidePart = Path.Combine(_outside, Part);
        File.WriteAllBytes(outsidePart, [9]);
        Directory.CreateSymbolicLink(Generation(1), _outside);
        Directory.CreateSymbolicLink(Path.Combine(Generation(), "linked-directory"), _outside);
        Store(2);
        Store(3);
    }

    void Because() => Store(4);

    [Fact] void should_keep_only_the_two_newest_generations() => _cache.Generations(_digest).ShouldEqual(Generation(4), Generation(3));
    [Fact] void should_not_delete_the_link() => new DirectoryInfo(Generation(1)).LinkTarget.ShouldNotBeNull();
    [Fact] void should_not_delete_the_link_target() => File.ReadAllBytes(Path.Combine(_outside, Part)).ShouldEqual([9]);
    [Fact] void should_read_the_latest_artifact() => _cache.TryRead(_digest)!.Parts[Part].ShouldEqual([4]);
}
