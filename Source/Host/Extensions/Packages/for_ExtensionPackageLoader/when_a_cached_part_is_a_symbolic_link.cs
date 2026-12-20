// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageLoader;

public class when_a_cached_part_is_a_symbolic_link : a_package_loader
{
    async Task Establish()
    {
        Build();
        await Load();
        var outside = Directory.CreateDirectory(Path.Combine(_folder, "outside"));
        var cached = Path.Combine(_options.CacheDirectory, _entry.Digest.Replace(':', '-'), "archive");
        var moved = Path.Combine(outside.FullName, "archive");
        File.Move(cached, moved);
        File.CreateSymbolicLink(cached, moved);
    }

    async Task Because() => _result = await Load();

    [Fact] void should_download_again() => _channel.Downloads.ShouldEqual(2);
    [Fact] void should_load_the_downloaded_package() => _result.Loaded.Single().Lock.ShouldEqual(_entry);
}
