// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Specifications;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache.given;

public abstract class a_cache : Specification
{
    protected const string Part = "archive";
    protected DirectoryInfo _folder = null!;
    protected ExtensionPackageCache _cache = null!;
    protected string _digest = null!;
    protected string _outside = null!;

    protected void Establish()
    {
        _folder = Directory.CreateTempSubdirectory("stage-cache-");
        _cache = new(Directory.CreateDirectory(Path.Combine(_folder.FullName, "cache")).FullName);
        _digest = PackageArtifact.Sha256([1]);
        _outside = Directory.CreateDirectory(Path.Combine(_folder.FullName, "outside")).FullName;
    }

    protected void Destroy() => _folder.Delete(recursive: true);

    protected string Generation(int number = 0) =>
        Path.Combine(_cache.Root, _digest.Replace(':', '-') + (number == 0 ? string.Empty : $".{number.ToString(CultureInfo.InvariantCulture)}"));

    protected void Store(byte value) => _cache.Store(_digest, new(new Dictionary<string, byte[]> { [Part] = [value] }));
}
