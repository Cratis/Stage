// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache;

public class when_a_part_is_a_symbolic_link : a_cache
{
    PackageArtifact? _artifact;

    void Establish()
    {
        Store(1);
        Store(2);
        var outsidePart = Path.Combine(_outside, "signature");
        File.WriteAllBytes(outsidePart, [2]);
        File.CreateSymbolicLink(Path.Combine(Generation(1), "signature"), outsidePart);
    }

    void Because() => _artifact = _cache.TryRead(_digest);

    [Fact] void should_reject_the_whole_generation_without_falling_back() => _artifact.ShouldBeNull();
}
