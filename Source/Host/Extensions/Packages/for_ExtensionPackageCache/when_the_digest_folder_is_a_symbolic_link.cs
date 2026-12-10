// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache;

public class when_the_digest_folder_is_a_symbolic_link : a_cache
{
    PackageArtifact? _artifact;

    void Establish()
    {
        File.WriteAllBytes(Path.Combine(_outside, Part), [1]);
        Directory.CreateSymbolicLink(Generation(), _outside);
    }

    void Because() => _artifact = _cache.TryRead(_digest);

    [Fact] void should_not_read_the_linked_directory() => _artifact.ShouldBeNull();
}
