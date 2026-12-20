// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageCache;

[SuppressMessage("Interoperability", "SYSLIB1054", Justification = "The test fixture does not require enabling unsafe compilation in the host.")]
public class when_a_publish_lock_entry_is_planted
{
    [Theory]
    [InlineData("symbolic link")]
    [InlineData("hard link")]
    [InlineData("directory")]
    public void should_publish_the_artifact(string kind)
    {
        var folder = Directory.CreateTempSubdirectory("stage-cache-");
        try
        {
            var root = Directory.CreateDirectory(Path.Combine(folder.FullName, "cache"));
            var planted = Path.Combine(root.FullName, ".publish.lock");
            var target = Path.Combine(folder.FullName, "outside");
            File.WriteAllBytes(target, [9]);
            switch (kind)
            {
                case "symbolic link":
                    File.CreateSymbolicLink(planted, target);
                    break;
                case "hard link":
                    var linked = OperatingSystem.IsWindows() ? CreateHardLink(planted, target, 0) : Link(target, planted) == 0;
                    linked.ShouldBeTrue();
                    break;
                case "directory":
                    Directory.CreateDirectory(planted);
                    break;
            }

            var cache = new ExtensionPackageCache(root.FullName);
            var digest = PackageArtifact.Sha256([1]);
            cache.Store(digest, new(new Dictionary<string, byte[]> { ["archive"] = [1] }));

            cache.TryRead(digest)!.Parts["archive"].ShouldEqual([1]);
            File.ReadAllBytes(target).ShouldEqual([9]);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CreateHardLink(string newName, string existingName, nint securityAttributes);

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [DllImport("libc", EntryPoint = "link")]
    [SuppressMessage("Security", "CA2101", Justification = "POSIX path parameters are explicitly marshalled as UTF-8, not UTF-16.")]
    static extern int Link([MarshalAs(UnmanagedType.LPUTF8Str)] string existingName, [MarshalAs(UnmanagedType.LPUTF8Str)] string newName);
}
