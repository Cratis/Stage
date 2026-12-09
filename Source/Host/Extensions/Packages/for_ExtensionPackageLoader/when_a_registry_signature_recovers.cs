// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Extensions;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.given;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageLoader;

public class when_a_registry_signature_recovers
{
    [Theory]
    [InlineData(false, PackageRefusalReason.NotSigned, true, null)]
    [InlineData(true, PackageRefusalReason.NotSigned, true, null)]
    [InlineData(true, PackageRefusalReason.SignatureInvalid, true, null)]
    [InlineData(true, PackageRefusalReason.SignatureInvalid, false, null)]
    [InlineData(true, PackageRefusalReason.SignatureInvalid, false, "malformed manifest")]
    [InlineData(true, PackageRefusalReason.SignatureInvalid, false, "missing blob")]
    [InlineData(true, PackageRefusalReason.SignatureInvalid, false, "corrupt blob")]
    public async Task should_admit_the_package_only_after_signature_recovery(bool previouslyCached, PackageRefusalReason reason, bool requireSignatures, string? cacheDamage)
    {
        const string repository = "acme/extension-mail";
        var files = PackageFixtures.Files();
        var archive = PackageFixtures.Archive(OciPackageChannel.Root, files);
        var registry = new FakeRegistry();
        var manifest = registry.Publish(repository, archive);
        var entry = PackageFixtures.Entry(archive, files["contract.play"], digest: FakeRegistry.Digest(manifest));
        var extensionLock = ExtensionLock.Empty.With(entry);
        var payload = PackageFixtures.CosignPayload(entry.Digest);
        if (reason == PackageRefusalReason.SignatureInvalid) registry.Publish(repository, archive, payload, [1, 2, 3]);

        using var http = new HttpClient(registry);
        using var key = PackageFixtures.NewKey();
        var options = new ExtensionPackageOptions { RequireSignatures = requireSignatures };
        options.Allow.Publishers = [entry.Publisher];
        options.Publishers[entry.Publisher] = new() { Keys = [PackageFixtures.Pem(key)] };
        var channel = new OciPackageChannel(new(http, options), options);
        var folder = Directory.CreateTempSubdirectory("stage-signature-recovery-");
        try
        {
            var cache = new ExtensionPackageCache(Path.Combine(folder.FullName, "cache"));
            var loader = new ExtensionPackageLoader(
                [channel],
                cache,
                new(options, ProjectExtensionPolicy.None),
                new(PackageFixtures.StageVersion, PackageFixtures.ScreenplayVersion),
                options,
                new(Path.Combine(folder.FullName, "contracts")),
                NullLogger.Instance);
            if (previouslyCached)
            {
                var download = await channel.Download(entry, CancellationToken.None);
                var parts = new Dictionary<string, byte[]>(download.Parts, StringComparer.Ordinal);
                var blob = $"signature-blob-{FakeRegistry.Digest(payload)["sha256:".Length..]}";
                switch (cacheDamage)
                {
                    case "malformed manifest": parts["signature-manifest.json"] = "{"u8.ToArray(); break;
                    case "missing blob": parts.Remove(blob); break;
                    case "corrupt blob": parts[blob] = [0]; break;
                }

                cache.Store(entry.Digest, new(parts));
            }

            if (!requireSignatures) registry.RemoveSignature(repository, entry.Digest);
            var refused = await loader.Load(extensionLock);
            refused.Loaded.ShouldBeEmpty();
            refused.Refusals.Single().Reason.ShouldEqual(reason);
            if (!previouslyCached) cache.TryRead(entry.Digest).ShouldBeNull();

            registry.Publish(repository, archive, payload, PackageFixtures.Sign(key, payload).Signature);

            var recovered = await loader.Load(extensionLock);

            recovered.Refusals.ShouldBeEmpty();
            recovered.Loaded.Single().SignatureVerified.ShouldBeTrue();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
