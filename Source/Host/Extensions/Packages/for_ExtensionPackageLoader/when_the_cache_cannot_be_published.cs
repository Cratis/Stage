// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageLoader;

public class when_the_cache_cannot_be_published : a_package_loader
{
    string _backend = null!;

    void Establish()
    {
        _files = PackageFixtures.Files(PackageFixtures.Contract(extra: "  backend runtime dotnet 10 assembly \"server.dll\""));
        _files["backend/server.dll"] = [1, 2, 3];
        Build();
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(_options.CacheDirectory, [9]);
    }

    async Task Because()
    {
        _result = await Load();
        _backend = Path.Combine(_folder, "backend");
        _result.Loaded.Single().UnpackBackend(_backend);
    }

    [Fact] void should_unpack_the_verified_download() => File.ReadAllBytes(Path.Combine(_backend, "server.dll")).ShouldEqual([1, 2, 3]);
}
