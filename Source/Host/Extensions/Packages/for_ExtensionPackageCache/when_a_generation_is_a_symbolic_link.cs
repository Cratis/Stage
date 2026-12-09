// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache;

public class when_a_generation_is_a_symbolic_link
{
    [Fact]
    public void should_only_read_the_cached_artifact()
    {
        const string part = "archive";
        var folder = Directory.CreateTempSubdirectory("stage-cache-link-");
        try
        {
            var cache = new ExtensionPackageCache(Path.Combine(folder.FullName, "cache"));
            var original = new byte[] { 1 };
            var digest = PackageArtifact.Sha256(original);
            cache.Store(digest, new(new Dictionary<string, byte[]> { [part] = original }));

            var outside = Directory.CreateDirectory(Path.Combine(folder.FullName, "outside"));
            File.WriteAllBytes(Path.Combine(outside.FullName, part), [2]);
            Directory.CreateSymbolicLink(Path.Combine(cache.Root, $"{digest.Replace(':', '-')}.1"), outside.FullName);

            Assert.Equal(original, cache.TryRead(digest)?.Parts[part]);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
