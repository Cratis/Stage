// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Cratis.Stage.Rendering.Cratis.Execution;

// Directory-relative, no-follow opens keep validation and access together even if a mount changes.
internal static class WorkerDocumentProbe
{
    internal static bool CanReadAll(string root, IEnumerable<string> documents)
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS()) return false;
        var (directory, noFollow) = (OperatingSystem.IsMacOS(), RuntimeInformation.ProcessArchitecture) switch
        {
            (true, _) => (0x100000, 0x100),
            (false, Architecture.Arm64 or Architecture.Arm) => (0x4000, 0x8000),
            (false, Architecture.X64 or Architecture.X86) => (0x10000, 0x20000),
            _ => (0, 0)
        };
        if (noFollow == 0) return false;
        var nonBlocking = OperatingSystem.IsMacOS() ? 4 : 0x800;
        using var anchor = Handle(Open(root, directory | noFollow));
        return !anchor.IsInvalid && documents.All(path => Probe(anchor, path.Split('/'), 0));

        bool Probe(SafeFileHandle parent, string[] parts, int index)
        {
            var last = index == parts.Length - 1;
            using var entry = Handle(OpenAt(parent, parts[index], noFollow | (last ? nonBlocking : directory)));
            if (entry.IsInvalid) return false;
            return last ? Stat(entry, out var status) == 0 && (status.Mode & 0xf000) == 0x8000 : Probe(entry, parts, index + 1);
        }
    }

    static SafeFileHandle Handle(int fd) => new(fd, ownsHandle: true);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "SYSLIB1054", Justification = "LibraryImport requires unsafe compilation; keep the renderer project safe-only.")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [DllImport("libc", BestFitMapping = false, ThrowOnUnmappableChar = true, EntryPoint = "open")]
    static extern int Open(string path, int flags);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "SYSLIB1054", Justification = "LibraryImport requires unsafe compilation; keep the renderer project safe-only.")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [DllImport("libc", BestFitMapping = false, ThrowOnUnmappableChar = true, EntryPoint = "openat")]
    static extern int OpenAt(SafeFileHandle parent, string segment, int flags);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "SYSLIB1054", Justification = "LibraryImport requires unsafe compilation; keep the renderer project safe-only.")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [DllImport("System.Native", EntryPoint = "SystemNative_FStat")]
    static extern int Stat(SafeFileHandle handle, out FileStatus status);

    // The runtime PAL normalizes platform-specific stat layouts; only its leading Flags/Mode are needed.
    [StructLayout(LayoutKind.Sequential, Size = 256)]
    struct FileStatus
    {
        internal int Flags;
        internal int Mode;
    }
}
