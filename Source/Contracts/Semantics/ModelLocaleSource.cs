// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Formats.Tar;
using System.Text.RegularExpressions;
using Cratis.Screenplay.Syntax;

namespace Cratis.Stage.Contracts.Semantics;

/// <summary>
/// Retains the source authority and companion catalogs without making locale admission a semantic loading requirement.
/// </summary>
/// <param name="Application">The merged syntax of the compiled documents.</param>
/// <param name="Files">The ordinal, root-relative catalog snapshot.</param>
/// <param name="ReadFailure">A failure deferred until a renderer needs the snapshot.</param>
internal sealed partial record ModelLocaleSource(ApplicationSyntax Application, ImmutableSortedDictionary<string, string> Files, SemanticModelLoadDiagnostic? ReadFailure)
{
    [GeneratedRegex("^[A-Za-z]{2,8}(?:-[A-Za-z0-9]{2,8})*$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex LocaleSegment { get; }

    internal static ModelLocaleSource Capture(ApplicationSyntax application, string? root, CancellationToken cancellationToken)
    {
        var files = ImmutableSortedDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        if (root is null) return new(application, files.ToImmutable(), null);

        // Match StringsFiles' recursive .strings discovery without traversing linked directories.
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Device,
            MatchCasing = MatchCasing.CaseInsensitive,
            IgnoreInaccessible = false
        };
        string? relative = null;
        try
        {
            foreach (var file in new DirectoryInfo(root).EnumerateFiles("*.strings", options).OrderBy(file => file.FullName, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsLocaleCatalogName(file.Name)) continue;
                relative = Path.GetRelativePath(root, file.FullName).Replace(Path.DirectorySeparatorChar, '/');
                if (IsRegularFile(file)) files.Add(relative, File.ReadAllText(file.FullName));
            }

            return new(application, files.ToImmutable(), null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new(application, files.ToImmutable(), new("STAGE-PLAN-005", exception.Message, relative));
        }
    }

    // Only <base>.<locale>.strings files are locale catalogs; other .strings names (for example Localizable.strings) are not ours.
    static bool IsLocaleCatalogName(string name)
    {
        if (!name.EndsWith(".strings", StringComparison.Ordinal)) return false;
        var stem = name[..^".strings".Length];
        var separator = stem.LastIndexOf('.');
        return separator > 0 && LocaleSegment.IsMatch(stem[(separator + 1)..]);
    }

    static bool IsRegularFile(FileInfo file)
    {
        file.Refresh();
        if (file.LinkTarget is not null) return false;

        var attributes = file.Attributes;
        if (attributes.HasFlag(FileAttributes.Directory)) return false;
        if (attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        if (attributes.HasFlag(FileAttributes.Device)) return false;

        if (OperatingSystem.IsWindows() || file.Length > 0) return true;

        // Unix FIFOs have length zero and no Device attribute. The tar writer checks the real type
        // without opening a FIFO for reading, which could otherwise block the semantic loader.
        using var probe = new MemoryStream();
        try
        {
            using var writer = new TarWriter(probe, TarEntryFormat.Pax, leaveOpen: true);
            writer.WriteEntry(file.FullName, "probe");
        }
        catch (InvalidOperationException)
        {
            // Some special files, such as Unix sockets, cannot be represented in a tar archive.
            return false;
        }

        probe.Position = 0;
        using var reader = new TarReader(probe);
        return reader.GetNextEntry()?.EntryType == TarEntryType.RegularFile;
    }
}
