// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Extensions;
using Microsoft.Win32.SafeHandles;
using static Cratis.Stage.Host.Extensions.Packages.ExtensionPackageGenerations;

namespace Cratis.Stage.Host.Extensions.Packages;

/// <summary>
/// Keeps what channels downloaded, by digest. The cache holds bytes and nothing it holds is trusted: every read is verified again against the lock,
/// and an entry that no longer verifies is downloaded again.
/// </summary>
/// <param name="root">The folder the cache lives in.</param>
public sealed class ExtensionPackageCache(string root)
{
    // Generation 0 is the legacy digest directory; later generations are sibling directories suffixed with .<number>.
    // Staging directories are siblings too, but their .<guid>.tmp suffix keeps them out of the generation scan.
    const int PublishAttempts = 16;
    static readonly TimeSpan _defaultPublicationLockTimeout = TimeSpan.FromSeconds(10);

    readonly TimeSpan _publicationLockTimeout = _defaultPublicationLockTimeout;

    internal ExtensionPackageCache(string root, TimeSpan publicationLockTimeout)
        : this(root) => _publicationLockTimeout = publicationLockTimeout;

    /// <summary>
    /// Gets the folder Stage keeps by default, in the local application data folder.
    /// </summary>
    public static string DefaultRoot { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cratis", "Stage", "extensions");

    /// <summary>
    /// Gets the folder the cache lives in.
    /// </summary>
    public string Root => root;

    /// <summary>
    /// Reads the newest real generation kept for a digest, without following links.
    /// </summary>
    /// <param name="digest">The digest from the lock.</param>
    /// <returns>The <see cref="PackageArtifact"/>, or null when no usable generation is kept.</returns>
    public PackageArtifact? TryRead(string digest) => ReadCurrent(digest)?.Artifact;

    /// <summary>
    /// Publishes a verified download as a new immutable generation.
    /// </summary>
    /// <param name="digest">The digest from the lock.</param>
    /// <param name="artifact">The <see cref="PackageArtifact"/>.</param>
    /// <exception cref="ArgumentException">Thrown when there are no parts, or when the digest or a part name is not safe to use as a path.</exception>
    public void Store(string digest, PackageArtifact artifact) => _ = Publish(digest, artifact);

    internal IReadOnlyList<string> Generations(string digest)
    {
        var stem = DigestName(digest);
        try
        {
            using var directory = OpenRoot(root);
            return directory.IsInvalid ? [] : [.. RealGenerations(directory, stem).Select(entry => Path.Combine(root, entry.Name))];
        }
        catch (IOException)
        {
            return [];
        }
    }

    internal (string Generation, PackageArtifact Artifact)? ReadCurrent(string digest)
    {
        var generations = Generations(digest);
        if (generations.Count == 0) return null;
        var generation = generations[0];
        return Read(generation) is { } artifact ? (generation, artifact) : null;
    }

    internal PackageArtifact? Read(string generation)
    {
        var name = Path.GetFileName(generation);
        try
        {
            using var directory = OpenRoot(root);
            if (directory.IsInvalid || KindOf(directory, name) != Kind.Directory) return null;
            using var opened = OpenDirectory(directory, name);
            if (opened.IsInvalid) return null;

            var parts = ReadParts(opened, StillInCache);
            return StillInCache() ? parts : null;

            bool StillInCache() => IsCurrentDirectory(directory, name, opened);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal string Publish(string digest, PackageArtifact artifact)
    {
        var stem = DigestName(digest);
        if (artifact.Parts.Count == 0) throw new ArgumentException("A cache generation needs at least one part.", nameof(artifact));
        foreach (var name in artifact.Parts.Keys) ValidatePartName(name, nameof(artifact));

        Directory.CreateDirectory(root);
        using var directory = OpenRoot(root);
        if (directory.IsInvalid) throw new IOException("Could not open the extension package cache.");
        var staging = $"{stem}.{Guid.NewGuid():N}.tmp";
        Directory.CreateDirectory(Path.Combine(root, staging));
        try
        {
            StageParts(directory, staging, artifact);
            return WithPublicationLock(directory, _publicationLockTimeout, () => PublishStaging(directory, root, stem, staging));
        }
        finally
        {
            RemoveDirectory(directory, staging);
        }
    }

    static PackageArtifact? ReadParts(SafeFileHandle directory, Func<bool> stillInCache)
    {
        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var name in Names(directory))
        {
            if (KindOf(directory, name) != Kind.File) return null;
            if (!PackageArtifact.IsValidName(name) || name.EndsWith(".tmp", StringComparison.Ordinal)) continue;
            if (ReadPart(directory, name, stillInCache) is not { } bytes) return null;
            parts.Add(name, bytes);
        }

        return parts.Count == 0 ? null : new(parts);
    }

    static void StageParts(SafeFileHandle directory, string staging, PackageArtifact artifact)
    {
        using var opened = OpenDirectory(directory, staging);
        if (opened.IsInvalid) throw new IOException("Could not open the extension package cache staging directory.");
        foreach (var (name, bytes) in artifact.Parts) WritePart(opened, name, bytes);
    }

    static string DigestName(string digest)
    {
        if (!ExtensionHashes.IsWellFormed(digest)) throw new ArgumentException($"'{digest}' is not a sha256 digest.", nameof(digest));
        return digest.Replace(':', '-');
    }

    static void ValidatePartName(string name, string parameter)
    {
        if (!PackageArtifact.IsValidName(name) || IsDotEntry(name)) throw new ArgumentException($"'{name}' is not a valid part name.", parameter);
    }

    static IEnumerable<(string Name, long Number)> Entries(SafeFileHandle directory, string stem)
    {
        foreach (var name in Names(directory))
        {
            if (GenerationNumber(name, stem) is { } number) yield return (name, number);
        }
    }

    static long? GenerationNumber(string name, string stem)
    {
        if (name.Equals(stem, StringComparison.Ordinal)) return 0;
        if (!name.StartsWith(stem + ".", StringComparison.Ordinal)) return null;
        var suffix = name.AsSpan(stem.Length + 1);
        if (suffix.IsEmpty || suffix[0] == '0') return null;
        return long.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    static IEnumerable<(string Name, long Number)> RealGenerations(SafeFileHandle directory, string stem) =>
        Entries(directory, stem).Where(entry => KindOf(directory, entry.Name) == Kind.Directory).OrderByDescending(entry => entry.Number);

    static string GenerationName(string stem, long number) => number == 0 ? stem : $"{stem}.{number.ToString(CultureInfo.InvariantCulture)}";

    static string PublishStaging(SafeFileHandle directory, string root, string stem, string staging)
    {
        for (var attempt = 0; attempt < PublishAttempts; attempt++)
        {
            var latest = Entries(directory, stem).Select(entry => entry.Number).DefaultIfEmpty(-1).Max();
            if (latest == long.MaxValue) throw new IOException("The extension package cache has run out of generation numbers.");
            var next = GenerationName(stem, latest + 1);
            if (!Move(directory, root, staging, next)) continue;

            Prune(directory, stem);
            return Path.Combine(root, next);
        }

        throw new IOException("Could not publish the extension package cache generation.");
    }

    static void Prune(SafeFileHandle directory, string stem)
    {
        try
        {
            // Count real generations, not generation numbers: a planted link can leave a gap.
            foreach (var entry in RealGenerations(directory, stem).Skip(2)) RemoveDirectory(directory, entry.Name);
        }
        catch (IOException)
        {
            // A later publish can retry pruning.
        }
    }
}
