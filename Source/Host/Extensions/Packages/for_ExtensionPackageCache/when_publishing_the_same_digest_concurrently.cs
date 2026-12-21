// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache;

public class when_publishing_the_same_digest_concurrently : a_cache
{
    string[] _published = [];

    async Task Because()
    {
        var other = new ExtensionPackageCache(_cache.Root);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = Enumerable.Range(0, 16).Select(Publish).ToArray();
        start.SetResult();
        _published = await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(30));

        async Task<string> Publish(int number)
        {
            await start.Task;
            return await Task.Run(() => (number % 2 == 0 ? _cache : other).Publish(_digest, new(new Dictionary<string, byte[]>
            {
                [Part] = [(byte)number],
                ["signature"] = [(byte)number]
            })));
        }
    }

    [Fact] void should_publish_to_distinct_generations() => _published.Distinct().Count().ShouldEqual(_published.Length);
    [Fact] void should_not_leave_staging_entries() => Directory.EnumerateFileSystemEntries(_cache.Root, "*.tmp").ShouldBeEmpty();
    [Fact]
    void should_read_parts_from_the_same_artifact()
    {
        var parts = _cache.TryRead(_digest)!.Parts;
        parts[Part].ShouldEqual(parts["signature"]);
    }
}
