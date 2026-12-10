// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache;

[SuppressMessage("Interoperability", "SYSLIB1054", Justification = "The test fixture does not require enabling unsafe compilation in the host.")]
public class when_a_root_entry_name_is_not_utf8 : a_cache
{
    byte[] _invalidName = [];

    void Establish()
    {
        // Use POSIX bytes: a managed path string cannot represent this name.
        _invalidName = [.. Encoding.UTF8.GetBytes(Path.Combine(_cache.Root, "entry-")), 0xff, 0];
        MakeDirectory(_invalidName, 0x1c0).ShouldEqual(0); // 0700
    }

    void Because() => Store(1);

    void Destroy() => RemoveDirectory(_invalidName).ShouldEqual(0);

    [LinuxFact]
    void should_publish_and_read_the_artifact() => _cache.TryRead(_digest)!.Parts[Part].ShouldEqual([1]);

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [DllImport("libc", EntryPoint = "mkdir")]
    static extern int MakeDirectory(byte[] path, uint mode);

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [DllImport("libc", EntryPoint = "rmdir")]
    static extern int RemoveDirectory(byte[] path);

    sealed class LinuxFactAttribute : FactAttribute
    {
        public LinuxFactAttribute()
        {
            if (!OperatingSystem.IsLinux()) Skip = "Requires a filesystem that accepts non-UTF-8 byte names.";
        }
    }
}
