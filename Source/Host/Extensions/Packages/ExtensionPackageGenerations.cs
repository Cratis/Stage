// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Cratis.Stage.Host.Extensions.Packages;

/// <summary>
/// Opens cache entries relative to directory handles, without traversing links or reparse points.
/// </summary>
[SuppressMessage("Interoperability", "SYSLIB1054", Justification = "Native cache operations do not require enabling unsafe compilation in the host.")]
internal static class ExtensionPackageGenerations
{
    const string PublicationLockTimedOut = "Timed out waiting to lock the extension package cache for publication.";

    internal enum Kind
    {
        Other,
        File,
        Directory
    }

    internal static bool IsDotEntry(string name) => name.Equals(".", StringComparison.Ordinal) || name.Equals("..", StringComparison.Ordinal);

    internal static SafeFileHandle OpenRoot(string root) => OperatingSystem.IsWindows() ? Windows.OpenRoot(Path.GetFullPath(root)) : Unix.OpenRoot(root);

    internal static SafeFileHandle OpenDirectory(SafeFileHandle parent, string name) =>
        OperatingSystem.IsWindows() ? Windows.OpenChild(parent, name, Kind.Directory) : Unix.OpenChild(parent, name, Kind.Directory);

    internal static Kind KindOf(SafeFileHandle parent, string name) =>
        OperatingSystem.IsWindows() ? Windows.KindOf(parent, name) : Unix.KindOf(parent, name);

    internal static IEnumerable<string> Names(SafeFileHandle directory) =>
        OperatingSystem.IsWindows() ? Windows.Names(directory) : Unix.Names(directory);

    internal static bool IsCurrentDirectory(SafeFileHandle root, string name, SafeFileHandle directory) =>
        IsCurrentEntry(root, name, directory, Kind.Directory);

    internal static byte[]? ReadPart(SafeFileHandle directory, string name, Func<bool> generationStillCurrent)
    {
        using var handle = OperatingSystem.IsWindows() ? Windows.OpenChild(directory, name, Kind.File) : Unix.OpenChild(directory, name, Kind.File);
        if (handle.IsInvalid) return null;
        using var stream = new FileStream(handle, FileAccess.Read);
        using var bytes = new MemoryStream();
        if (!StillCurrent()) return null;
        stream.CopyTo(bytes);
        return StillCurrent() ? bytes.ToArray() : null;

        bool StillCurrent() => IsCurrentEntry(directory, name, handle, Kind.File) && generationStillCurrent();
    }

    internal static void WritePart(SafeFileHandle directory, string name, byte[] bytes)
    {
        using var handle = OperatingSystem.IsWindows() ? Windows.CreatePart(directory, name) : Unix.CreatePart(directory, name);
        if (handle.IsInvalid) throw new IOException("Could not create a cache part.");
        using var stream = new FileStream(handle, FileAccess.Write);
        stream.Write(bytes);
    }

    // A delayed writer must not publish to a name that a faster writer has already published and pruned.
    internal static string WithPublicationLock(SafeFileHandle root, TimeSpan timeout, Func<string> publish)
    {
        if (OperatingSystem.IsWindows()) return Windows.WithPublicationLock(root, timeout, publish);
        Unix.LockPublication(root, timeout);
        return publish();
    }

    internal static bool Move(SafeFileHandle root, string rootPath, string staging, string generation)
    {
        if (!OperatingSystem.IsWindows()) return Unix.Move(root, staging, generation);
        try
        {
            Directory.Move(Path.Combine(rootPath, staging), Path.Combine(rootPath, generation));
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    internal static void RemoveDirectory(SafeFileHandle parent, string name)
    {
        try
        {
            if (OperatingSystem.IsWindows()) Windows.RemoveDirectory(parent, name);
            else Unix.RemoveDirectory(parent, name);
        }
        catch (IOException)
        {
            // Pruning is best effort: a reader or another process may be using the entry.
        }
    }

    static bool IsCurrentEntry(SafeFileHandle directory, string name, SafeFileHandle opened, Kind kind) => OperatingSystem.IsWindows()
        ? Windows.KindOf(directory, name) == kind // Windows child handles deny delete sharing, so the opened entry cannot be renamed.
        : Unix.IsCurrentEntry(directory, name, opened, kind);

    [SuppressMessage("Security", "CA2101", Justification = "POSIX path parameters are explicitly marshalled as UTF-8, not UTF-16.")]
    static class Unix
    {
        const string LibC = "libc";
        const int TypeMask = 0xf000;
        const int DirectoryType = 0x4000;
        const int FileType = 0x8000;
        const int PermissionUserReadWrite = 0x180;
        static bool IsMac => OperatingSystem.IsMacOS();
        static bool IsMacIntel => IsMac && RuntimeInformation.ProcessArchitecture == Architecture.X64;
        static bool IsArm => RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
        static bool Supported => (IsMac || OperatingSystem.IsLinux()) && RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64;
        static int CloseOnExec => IsMac ? 0x1000000 : 0x80000;
        static int NoFollow => IsMac ? 0x100 : LinuxNoFollow;
        static int LinuxNoFollow => IsArm ? 0x8000 : 0x20000;
        static int DirectoryOnly => IsMac ? 0x100000 : LinuxDirectoryOnly;
        static int LinuxDirectoryOnly => IsArm ? 0x4000 : 0x10000;
        static int NonBlocking => IsMac ? 4 : 0x800;

        internal static SafeFileHandle OpenRoot(string root) => Supported
            ? new(OpenAt(IsMac ? -2 : -100, root, CloseOnExec | DirectoryOnly), ownsHandle: true)
            : new(-1, ownsHandle: true);

        internal static Kind KindOf(SafeFileHandle directory, string name) =>
            StatusAt(directory, name, out var stat) == 0 ? KindOf(stat) : Kind.Other;

        internal static bool IsCurrentEntry(SafeFileHandle directory, string name, SafeFileHandle opened, Kind kind)
        {
            if (Status(opened.DangerousGetHandle().ToInt32(), out var openedStat) != 0) return false;
            if (StatusAt(directory, name, out var current) != 0 || KindOf(current) != kind) return false;
            return openedStat.Inode == current.Inode && Device(openedStat) == Device(current);
        }

        internal static SafeFileHandle OpenChild(SafeFileHandle directory, string name, Kind kind) =>
            VerifyKind(OpenAt(directory.DangerousGetHandle().ToInt32(), name, NoFollow | CloseOnExec | (kind == Kind.Directory ? DirectoryOnly : NonBlocking)), kind);

        internal static SafeFileHandle CreatePart(SafeFileHandle directory, string name)
        {
            const int createPart = 1 | 0x40 | 0x230; // PAL_O_WRONLY | PAL_O_EXCL | PAL_O_NOFOLLOW | PAL_O_CREAT | PAL_O_CLOEXEC
            try
            {
                return VerifyKind(CreateAt(directory, name, createPart, PermissionUserReadWrite).ToInt32(), Kind.File);
            }
            catch (EntryPointNotFoundException exception)
            {
                // A managed path open would lose the handle-relative no-follow guarantee.
                throw new IOException("This .NET runtime cannot safely publish extension packages: SystemNative_OpenAt is unavailable.", exception);
            }
        }

        internal static void LockPublication(SafeFileHandle root, TimeSpan timeout)
        {
            const int lockExclusiveNonBlocking = 2 | 4; // LOCK_EX | LOCK_NB
            const int interrupted = 4; // EINTR
            const int retryDelayMilliseconds = 10;
            var wouldBlock = IsMac ? 35 : 11; // EWOULDBLOCK
            var started = Stopwatch.GetTimestamp();
            do
            {
                // The lock is released when the publisher closes the root.
                if (Flock(root, lockExclusiveNonBlocking) == 0) return;
                var error = Marshal.GetLastPInvokeError();
                if (error == wouldBlock) Thread.Sleep(retryDelayMilliseconds);
                else if (error != interrupted) throw new IOException("Could not lock the extension package cache for publication.");
            }
            while (Stopwatch.GetElapsedTime(started) < timeout);

            throw new IOException(PublicationLockTimedOut);
        }

        internal static IEnumerable<string> Names(SafeFileHandle directory)
        {
            var cursor = OpenCursor(directory);
            try
            {
                for (var entry = ReadEntry(cursor); entry != 0; entry = ReadEntry(cursor))
                {
                    // d_name follows d_type (and d_namlen on Darwin). Never open or unlink an entry by a lossy name.
                    var name = Marshal.PtrToStringUTF8(entry + (IsMac ? 21 : 19))!;
                    if (!name.Contains('\uFFFD') && !IsDotEntry(name)) yield return name;
                }
            }
            finally
            {
                _ = CloseDirectoryCursor(cursor);
            }
        }

        internal static bool Move(SafeFileHandle root, string source, string destination) => RenameAt(root, source, root, destination) == 0;

        internal static void RemoveDirectory(SafeFileHandle parent, string name)
        {
            using var directory = OpenChild(parent, name, Kind.Directory);
            if (directory.IsInvalid) return;
            foreach (var child in Names(directory))
            {
                if (KindOf(directory, child) == Kind.Directory) RemoveDirectory(directory, child);
                else _ = UnlinkAt(directory, child, 0); // Unlinks the entry itself, even if replaced by a link.
            }

            _ = UnlinkAt(parent, name, IsMac ? 0x80 : 0x200); // AT_REMOVEDIR cannot unlink a link.
        }

        static nint OpenCursor(SafeFileHandle directory)
        {
            // fdopendir owns its descriptor. Open a fresh cursor with an independent directory offset.
            var fd = OpenAt(directory.DangerousGetHandle().ToInt32(), ".", CloseOnExec | DirectoryOnly | NoFollow);
            if (fd < 0) throw new IOException("Could not open a cache directory cursor.");
            var cursor = OpenDirectoryCursor(fd);
            if (cursor != 0) return cursor;
            _ = Close(fd);
            throw new IOException("Could not enumerate a cache directory.");
        }

        static nint ReadEntry(nint cursor)
        {
            var entry = IsMacIntel ? MacReadDirectory(cursor) : ReadDirectory(cursor);
            if (entry == 0 && Marshal.GetLastPInvokeError() != 0) throw new IOException("Could not enumerate a cache directory.");
            return entry;
        }

        static SafeFileHandle VerifyKind(int fd, Kind kind)
        {
            if (fd < 0) return new(-1, ownsHandle: true);
            if (Status(fd, out var stat) == 0 && KindOf(stat) == kind) return new(fd, ownsHandle: true);
            _ = Close(fd);
            return new(-1, ownsHandle: true);
        }

        static int Status(int fd, out StatBuffer stat) => IsMacIntel ? MacStat(fd, out stat) : Stat(fd, out stat);

        static int StatusAt(SafeFileHandle directory, string name, out StatBuffer stat)
        {
            var flags = IsMac ? 0x20 : 0x100; // AT_SYMLINK_NOFOLLOW
            var fd = directory.DangerousGetHandle().ToInt32();
            return IsMacIntel ? MacStatAt(fd, name, out stat, flags) : StatAt(fd, name, out stat, flags);
        }

        static ulong Device(StatBuffer stat) => IsMac ? stat.DarwinDevice : stat.LinuxDevice;

        static uint UnixMode(StatBuffer stat) => IsMac ? stat.DarwinMode : LinuxMode(stat);

        static uint LinuxMode(StatBuffer stat) => IsArm ? stat.LinuxArmMode : stat.LinuxX64Mode;

        static ulong LinkCount(StatBuffer stat) => IsMac ? stat.DarwinLinks : LinuxLinkCount(stat);

        static ulong LinuxLinkCount(StatBuffer stat) => IsArm ? stat.LinuxArmLinks : stat.LinuxX64Links;

        static Kind KindOf(StatBuffer stat) => (UnixMode(stat) & TypeMask) switch
        {
            DirectoryType => Kind.Directory,
            FileType when LinkCount(stat) == 1 => Kind.File,
            _ => Kind.Other
        };

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "openat")]
        static extern int OpenAt(int parent, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags);

        // Use the runtime's fixed-signature openat shim for O_CREAT: Darwin arm64 passes variadic mode on the stack.
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport("System.Native", EntryPoint = "SystemNative_OpenAt")]
        static extern nint CreateAt(SafeFileHandle parent, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags, int mode);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "fstat")]
        static extern int Stat(int fd, out StatBuffer stat);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "fstat$INODE64")]
        static extern int MacStat(int fd, out StatBuffer stat);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "fstatat")]
        static extern int StatAt(int fd, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, out StatBuffer stat, int flags);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "fstatat$INODE64")]
        static extern int MacStatAt(int fd, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, out StatBuffer stat, int flags);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "close")]
        static extern int Close(int fd);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "flock", SetLastError = true)]
        static extern int Flock(SafeFileHandle fd, int operation);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "fdopendir")]
        static extern nint OpenDirectoryCursor(int fd);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "readdir", SetLastError = true)]
        static extern nint ReadDirectory(nint cursor);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "readdir$INODE64", SetLastError = true)]
        static extern nint MacReadDirectory(nint cursor);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "closedir")]
        static extern int CloseDirectoryCursor(nint cursor);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "renameat")]
        static extern int RenameAt(SafeFileHandle parent, [MarshalAs(UnmanagedType.LPUTF8Str)] string source, SafeFileHandle newParent, [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(LibC, EntryPoint = "unlinkat")]
        static extern int UnlinkAt(SafeFileHandle parent, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags);

        // Native struct stat, for the supported 64-bit ABIs. Only st_dev, st_ino, st_mode and st_nlink are consumed.
        [StructLayout(LayoutKind.Explicit, Size = 256)]
        struct StatBuffer
        {
            [FieldOffset(0)]
            public uint DarwinDevice;

            [FieldOffset(0)]
            public ulong LinuxDevice;

            [FieldOffset(8)]
            public ulong Inode;

            [FieldOffset(4)]
            public ushort DarwinMode;

            [FieldOffset(6)]
            public ushort DarwinLinks;

            [FieldOffset(16)]
            public uint LinuxArmMode;

            [FieldOffset(16)]
            public ulong LinuxX64Links;

            [FieldOffset(20)]
            public uint LinuxArmLinks;

            [FieldOffset(24)]
            public uint LinuxX64Mode;
        }
    }

    static class Windows
    {
        const string Kernel = "kernel32.dll";
        const string Nt = "ntdll.dll";
        const uint ReadAttributes = 0x80;
        const uint ReadData = 1;
        const uint WriteData = 2;
        const uint Delete = 0x10000;
        const uint Synchronize = 0x100000;
        const uint Open = 1;
        const uint Create = 2;
        const uint ShareRead = 1;
        const uint ShareAll = 7;
        const uint OpenReparsePoint = 0x200000;

        // The operator may deliberately configure a linked root. Only this open follows links.
        internal static SafeFileHandle OpenRoot(string root) => CreateFile(root, ReadData | ReadAttributes, ShareAll, 0, 3, 0x2000000, 0);

        internal static Kind KindOf(SafeFileHandle parent, string name)
        {
            using var entry = OpenRelative(parent, name, ReadAttributes);
            return KindOf(entry);
        }

        internal static SafeFileHandle OpenChild(SafeFileHandle parent, string name, Kind kind) =>
            VerifyKind(OpenRelative(parent, name, ReadData | ReadAttributes, share: ShareRead), kind);

        internal static SafeFileHandle CreatePart(SafeFileHandle parent, string name) =>
            VerifyKind(OpenRelative(parent, name, WriteData | ReadAttributes, Create), Kind.File);

        internal static string WithPublicationLock(SafeFileHandle root, TimeSpan timeout, Func<string> publish)
        {
            using var mutex = OpenPublicationMutex(root);
            try
            {
                if (!mutex.WaitOne(timeout)) throw new IOException(PublicationLockTimedOut);
            }
            catch (AbandonedMutexException)
            {
                // Ownership was transferred. An interrupted publisher's staging is not a generation.
            }

            try
            {
                return publish();
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }

        internal static IEnumerable<string> Names(SafeFileHandle directory)
        {
            const int fileNamesInformation = 12;
            const int noMoreFiles = unchecked((int)0x80000006);
            var buffer = new byte[4096];
            byte restart = 1;
            while (true)
            {
                var status = QueryDirectory(directory, 0, 0, 0, out var io, buffer, buffer.Length, fileNamesInformation, 0, 0, restart);
                restart = 0;
                if (status == noMoreFiles) yield break;
                if (status < 0) throw new IOException("Could not enumerate a cache directory.");
                foreach (var name in ReadNameBatch(buffer, io.Information)) yield return name;
            }
        }

        internal static void RemoveDirectory(SafeFileHandle parent, string name)
        {
            using var entry = OpenRelative(parent, name, ReadData | ReadAttributes | Delete);
            if (KindOf(entry) == Kind.Directory) RemoveTree(entry);
        }

        static Mutex OpenPublicationMutex(SafeFileHandle root)
        {
            // Use the directory's identity so aliases of the root share a mutex.
            const int fileIdInfo = 18;
            if (!GetFileId(root, fileIdInfo, out var id, 24)) throw new IOException("Could not identify the extension package cache for publication.");
            var name = $@"Global\Cratis.Stage.ExtensionPackageCache.{id.Volume:X16}.{id.Low:X16}{id.High:X16}";
            try
            {
                return new(initiallyOwned: false, name);
            }
            catch (WaitHandleCannotBeOpenedException exception)
            {
                throw new IOException("Could not lock the extension package cache for publication.", exception);
            }
        }

        static IEnumerable<string> ReadNameBatch(byte[] buffer, nuint bytes)
        {
            for (var offset = 0; (nuint)offset < bytes;)
            {
                var length = BitConverter.ToInt32(buffer, offset + 8);
                var name = new string(MemoryMarshal.Cast<byte, char>(buffer.AsSpan(offset + 12, length)));
                if (!IsDotEntry(name)) yield return name;
                var next = BitConverter.ToInt32(buffer, offset);
                if (next == 0) yield break;
                offset += next;
            }
        }

        static void RemoveTree(SafeFileHandle entry)
        {
            foreach (var child in Names(entry))
            {
                using var handle = OpenRelative(entry, child, ReadData | ReadAttributes | Delete);
                if (handle.IsInvalid) continue;
                if (KindOf(handle) == Kind.Directory) RemoveTree(handle);
                else _ = SetDisposition(handle, 4, 1, 4);
            }

            _ = SetDisposition(entry, 4, 1, 4); // FileDispositionInfo; a nonempty directory is not removed.
        }

        static Kind KindOf(SafeFileHandle handle)
        {
            if (handle.IsInvalid || GetFileType(handle) != 1) return Kind.Other;
            if (!GetAttributes(handle, 9, out var tag, 8)) return Kind.Other;
            if (tag.Attributes.HasFlag(FileAttributes.ReparsePoint)) return Kind.Other;
            if (tag.Attributes.HasFlag(FileAttributes.Directory)) return Kind.Directory;
            return HasSingleLink(handle) ? Kind.File : Kind.Other;
        }

        // FileStandardInfo reports the opened inode's hard-link count, not a second path lookup.
        static bool HasSingleLink(SafeFileHandle handle) => GetStandardInfo(handle, 1, out var info, 24) && info.NumberOfLinks == 1;

        static SafeFileHandle VerifyKind(SafeFileHandle handle, Kind kind)
        {
            if (KindOf(handle) == kind) return handle;
            handle.Dispose();
            return new(-1, ownsHandle: true);
        }

        static SafeFileHandle OpenRelative(SafeFileHandle parent, string name, uint access, uint disposition = Open, uint share = ShareAll)
        {
            // Native FILE_OPEN_REPARSE_POINT is the handle-relative form of FILE_FLAG_OPEN_REPARSE_POINT.
            var text = Marshal.StringToHGlobalUni(name);
            var nativeName = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
            try
            {
                var length = checked((ushort)(name.Length * 2));
                Marshal.StructureToPtr(new UnicodeString(length, length, text), nativeName, fDeleteOld: false);
                var attributes = new ObjectAttributes(Marshal.SizeOf<ObjectAttributes>(), parent.DangerousGetHandle(), nativeName, 0, 0, 0);
                var status = CreateRelative(out var handle, access | Synchronize, in attributes, out _, 0, 0, share, disposition, OpenReparsePoint | 0x20, 0, 0);
                if (status >= 0) return handle;
                handle.Dispose();
                return new(-1, ownsHandle: true);
            }
            finally
            {
                Marshal.FreeHGlobal(nativeName);
                Marshal.FreeHGlobal(text);
            }
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(Kernel, EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(Nt, EntryPoint = "NtCreateFile")]
        static extern int CreateRelative(out SafeFileHandle file, uint access, in ObjectAttributes attributes, out IoStatus ioStatus, nint allocationSize, uint fileAttributes, uint share, uint disposition, uint options, nint eaBuffer, uint eaLength);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(Nt, EntryPoint = "NtQueryDirectoryFile")]
        static extern int QueryDirectory(SafeFileHandle file, nint @event, nint apc, nint apcContext, out IoStatus ioStatus, [Out] byte[] buffer, int length, int informationClass, byte singleEntry, nint fileName, byte restartScan);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(Kernel)]
        static extern uint GetFileType(SafeFileHandle file);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(Kernel, EntryPoint = "GetFileInformationByHandleEx")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetAttributes(SafeFileHandle file, int informationClass, out AttributeTag tag, uint length);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(Kernel, EntryPoint = "GetFileInformationByHandleEx")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetStandardInfo(SafeFileHandle file, int informationClass, out StandardInfo info, uint length);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(Kernel, EntryPoint = "SetFileInformationByHandle")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetDisposition(SafeFileHandle file, int informationClass, in int delete, uint length);

        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        [DllImport(Kernel, EntryPoint = "GetFileInformationByHandleEx")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetFileId(SafeFileHandle file, int informationClass, out FileIdInfo info, uint length);

        [StructLayout(LayoutKind.Sequential)]
        readonly record struct UnicodeString(ushort Length, ushort MaximumLength, nint Buffer);

        [StructLayout(LayoutKind.Sequential)]
        readonly record struct ObjectAttributes(int Length, nint RootDirectory, nint ObjectName, uint Attributes, nint SecurityDescriptor, nint SecurityQualityOfService);

        [StructLayout(LayoutKind.Sequential)]
        readonly record struct IoStatus(nint Status, nuint Information);

        [StructLayout(LayoutKind.Sequential)]
        readonly record struct AttributeTag(FileAttributes Attributes, uint ReparseTag);

        [StructLayout(LayoutKind.Sequential)]
        readonly record struct StandardInfo(long AllocationSize, long EndOfFile, uint NumberOfLinks, byte DeletePending, byte Directory);

        [StructLayout(LayoutKind.Sequential)]
        readonly record struct FileIdInfo(ulong Volume, ulong Low, ulong High);
    }
}
