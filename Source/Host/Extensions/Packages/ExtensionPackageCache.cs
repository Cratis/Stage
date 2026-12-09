// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Screenplay.Extensions;

namespace Cratis.Stage.Host.Extensions.Packages;

/// <summary>
/// Keeps what channels downloaded, by digest. The cache holds bytes and nothing it holds is trusted: every read is verified again against the lock,
/// and an entry that no longer verifies is downloaded again.
/// </summary>
/// <param name="root">The folder the cache lives in.</param>
public sealed class ExtensionPackageCache(string root)
{
    /// <summary>
    /// Gets the folder Stage keeps by default, in the local application data folder.
    /// </summary>
    public static string DefaultRoot { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cratis", "Stage", "extensions");

    /// <summary>
    /// Gets the folder the cache lives in.
    /// </summary>
    public string Root => root;

    /// <summary>
    /// Reads what was kept for a digest.
    /// </summary>
    /// <param name="digest">The digest from the lock.</param>
    /// <returns>The <see cref="PackageArtifact"/>, or null when nothing is kept.</returns>
    public PackageArtifact? TryRead(string digest) => Read(Find(digest));

    /// <summary>
    /// Keeps a verified download as the current generation without removing older generations.
    /// </summary>
    /// <param name="digest">The digest from the lock.</param>
    /// <param name="artifact">The <see cref="PackageArtifact"/>.</param>
    /// <exception cref="ArgumentException">Thrown when the digest or a part name is not safe to use as a path.</exception>
    public void Store(string digest, PackageArtifact artifact) => Store(digest, artifact, null, null);

    internal static PackageArtifact? Read(string folder)
    {
        if (!Directory.Exists(folder)) return null;

        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(folder))
        {
            var name = Path.GetFileName(file);
            if (!PackageArtifact.IsValidName(name) || name.EndsWith(".tmp", StringComparison.Ordinal)) continue;
            parts[name] = File.ReadAllBytes(file);
        }

        return parts.Count == 0 ? null : new(parts);
    }

    internal string Find(string digest)
    {
        var folder = FolderOf(digest);
        return GenerationFolder(folder, CurrentGeneration(folder));
    }

    internal string Store(string digest, PackageArtifact artifact, string? observed, Func<PackageArtifact, bool>? acceptWinner)
    {
        var folder = FolderOf(digest);
        var staging = folder + "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(staging);
        try
        {
            foreach (var (name, bytes) in artifact.Parts)
            {
                if (!PackageArtifact.IsValidName(name)) throw new ArgumentException($"'{name}' is not a valid part name.", nameof(artifact));
                File.WriteAllBytes(Path.Combine(staging, name), bytes);
            }

            return Publish(folder, staging, observed, acceptWinner);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    static string Publish(string folder, string staging, string? observed, Func<PackageArtifact, bool>? acceptWinner)
    {
        while (true)
        {
            var current = CurrentGeneration(folder);
            var winner = GenerationFolder(folder, current);
            if (current >= 0 && winner != observed && AcceptWinner(winner, acceptWinner)) return winner;

            var next = GenerationFolder(folder, current + 1);
            try
            {
                // A generation is either absent or fully published; no writer removes an older one.
                Directory.Move(staging, next);
                return next;
            }
            catch (IOException) when (Directory.Exists(next))
            {
                // Another writer advanced this digest. Read and validate its generation before using it.
            }
        }
    }

    static bool AcceptWinner(string folder, Func<PackageArtifact, bool>? accept) => accept is not null && Read(folder) is { } stored && accept(stored);

    static long CurrentGeneration(string folder)
    {
        var latest = Directory.Exists(folder) ? 0L : -1L;
        var parent = Path.GetDirectoryName(folder)!;
        if (parent.Length == 0) parent = ".";
        if (!Directory.Exists(parent)) return latest;

        var prefix = Path.GetFileName(folder) + ".";
        foreach (var candidate in Directory.EnumerateDirectories(parent, prefix + "*"))
        {
            latest = Math.Max(latest, ReadGeneration(Path.GetFileName(candidate), prefix));
        }

        return latest;
    }

    static long ReadGeneration(string name, string prefix)
    {
        if (!name.StartsWith(prefix, StringComparison.Ordinal)) return -1;
        var suffix = name.AsSpan(prefix.Length);
        if (suffix.IsEmpty || suffix[0] == '0') return -1;
        return long.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : -1;
    }

    static string GenerationFolder(string folder, long generation) => generation <= 0 ? folder : $"{folder}.{generation.ToString(CultureInfo.InvariantCulture)}";

    string FolderOf(string digest)
    {
        if (!ExtensionHashes.IsWellFormed(digest)) throw new ArgumentException($"'{digest}' is not a sha256 digest.", nameof(digest));
        return Path.Combine(root, digest.Replace(':', '-'));
    }
}
