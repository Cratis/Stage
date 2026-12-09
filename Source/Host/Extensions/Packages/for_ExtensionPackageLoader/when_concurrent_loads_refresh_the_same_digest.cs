// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageLoader;

public class when_concurrent_loads_refresh_the_same_digest : a_package_loader
{
    byte[][] _unpacked = [];

    async Task Because()
    {
        _files = PackageFixtures.Files(PackageFixtures.Contract(extra: "  backend runtime dotnet 10 assembly \"server.dll\""));
        _files["backend/server.dll"] = [1, 2, 3];
        Build();

        var cache = new ExtensionPackageCache(_options.CacheDirectory);
        var invalid = new PackageArtifact(new Dictionary<string, byte[]> { ["archive"] = [9] });
        var downloading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _channel.DownloadGate = downloading.Task;
        var first = Load();
        var second = Load();

        // Neither loader has published, but a generation both must reject is now visible.
        cache.Store(_entry.Digest, invalid);
        downloading.SetResult();
        var loaded = await Task.WhenAll(first, second);

        // Later writes must not change which artifact either admitted load activates from.
        cache.Store(_entry.Digest, invalid);
        _unpacked = [.. loaded.Select((result, index) =>
        {
            var backend = Path.Combine(_folder, $"backend-{index}");
            result.Loaded.Single().UnpackBackend(backend);
            return File.ReadAllBytes(Path.Combine(backend, "server.dll"));
        })];
    }

    [Fact] void should_activate_both_backends_from_the_verified_generation() => _unpacked.All(bytes => bytes.SequenceEqual(_files["backend/server.dll"])).ShouldBeTrue();
}
