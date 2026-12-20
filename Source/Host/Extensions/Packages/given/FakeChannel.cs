// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Extensions;

namespace Cratis.Stage.Host.Extensions.Packages.given;

/// <summary>
/// A channel that serves one archive from memory and counts what was asked of it. Its digest is the sha256 of the archive.
/// </summary>
/// <param name="archive">The archive it serves.</param>
/// <param name="root">The folder in the archive that is the package.</param>
/// <param name="signatures">The signatures it reports.</param>
public sealed class FakeChannel(byte[] archive, string root, IReadOnlyList<PackageSignature> signatures) : IPackageChannel
{
    int _downloads;
    int _opens;

    public int Downloads => _downloads;

    public int Opens => _opens;

    public Task? DownloadGate { get; set; }

    public byte[] Archive { get; set; } = archive;

    public bool Handles(string resolved) => true;

    public async Task<PackageArtifact> Download(ExtensionLockEntry entry, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _downloads);
        if (DownloadGate is { } gate) await gate.WaitAsync(cancellationToken);
        return new(new Dictionary<string, byte[]> { ["archive"] = Archive });
    }

    public FetchedPackage Open(ExtensionLockEntry entry, PackageArtifact artifact)
    {
        Interlocked.Increment(ref _opens);
        var bytes = artifact.Parts["archive"];
        if (ExtensionHashes.Of(bytes) != entry.Digest) throw new PackageRefusedException(PackageRefusalReason.DigestMismatch, "The archive does not have the locked digest.");
        return new([bytes], root, signatures, payload => PackageSignatureVerifier.PayloadNamesDigest(payload, entry.Digest));
    }
}
