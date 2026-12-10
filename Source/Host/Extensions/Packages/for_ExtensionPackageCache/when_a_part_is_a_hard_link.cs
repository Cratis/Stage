// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache;

[SuppressMessage("Interoperability", "SYSLIB1054", Justification = "The test fixture does not require enabling unsafe compilation in the host.")]
public class when_a_part_is_a_hard_link : a_cache
{
    PackageArtifact? _artifact;

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CreateHardLink(string newName, string existingName, nint securityAttributes);

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [DllImport("libc", EntryPoint = "link")]
    [SuppressMessage("Security", "CA2101", Justification = "POSIX path parameters are explicitly marshalled as UTF-8, not UTF-16.")]
    static extern int Link([MarshalAs(UnmanagedType.LPUTF8Str)] string existingName, [MarshalAs(UnmanagedType.LPUTF8Str)] string newName);

    void Establish()
    {
        Store(1);
        var part = Path.Combine(Generation(), Part);
        var outsidePart = Path.Combine(_outside, Part);
        File.Move(part, outsidePart);
        var linked = OperatingSystem.IsWindows() ? CreateHardLink(part, outsidePart, 0) : Link(outsidePart, part) == 0;
        if (!linked) throw new IOException("Could not create the hard link for the specification.");
    }

    void Because() => _artifact = _cache.TryRead(_digest);

    [Fact] void should_reject_a_part_with_an_outside_hard_link() => _artifact.ShouldBeNull();
}
