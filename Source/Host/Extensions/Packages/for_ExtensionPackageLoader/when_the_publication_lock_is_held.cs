// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Extensions;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.given;
using Xunit;
using static Cratis.Stage.Host.Extensions.Packages.ExtensionPackageGenerations;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageLoader;

public class when_the_publication_lock_is_held : a_package_loader
{
    static readonly TimeSpan _deadline = TimeSpan.FromSeconds(5);

    ExtensionPackageCache _cache = null!;
    string _backend = null!;

    void Establish()
    {
        _files = PackageFixtures.Files(PackageFixtures.Contract(extra: "  backend runtime dotnet 10 assembly \"server.dll\""));
        _files["backend/server.dll"] = [1, 2, 3];
        Build();
        _cache = new(_options.CacheDirectory, TimeSpan.FromMilliseconds(50));
        Directory.CreateDirectory(_cache.Root);
        _backend = Path.Combine(_folder, "backend");
    }

    async Task Because()
    {
        Task<ExtensionPackageSet>? loading = null;
        try
        {
            using var holder = OpenRoot(_cache.Root);
            WithPublicationLock(holder, _deadline, () =>
            {
                // A Windows mutex is reentrant on its owning thread, so load on another thread.
                loading = Task.Run(() => Loader(_cache).Load(ExtensionLock.Empty.With(_entry)));
                _result = loading.WaitAsync(_deadline).GetAwaiter().GetResult();
                return string.Empty;
            });
        }
        finally
        {
            // If the deadline fired, let the loader finish after releasing the lock before tearing down the cache.
            if (loading is not null) await loading.WaitAsync(_deadline);
        }

        _result.Loaded.Single().UnpackBackend(_backend);
    }

    [Fact]
    void should_unpack_the_verified_download_without_publishing_it()
    {
        _result.Loaded.Single().SignatureVerified.ShouldBeTrue();
        File.ReadAllBytes(Path.Combine(_backend, "server.dll")).ShouldEqual([1, 2, 3]);
        _cache.TryRead(_entry.Digest).ShouldBeNull();
    }
}
