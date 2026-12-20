// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.Extensions;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.given;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_ExtensionPackageLoader;

public class when_registry_metadata_is_malformed
{
    [Theory]
    [InlineData(false, "[]")]
    [InlineData(false, """{"layers":{}}""")]
    [InlineData(false, """{"layers":[null]}""")]
    [InlineData(false, """{"layers":[{"digest":"registry-private"}]}""")]
    [InlineData(false, """{"layers":[{"digest":"$digest","mediaType":true}]}""")]
    [InlineData(false, """{"layers":[{"digest":"$digest","mediaType":"tar","annotations":[]}]}""")]
    [InlineData(true, """{"dist":[]}""")]
    [InlineData(true, """{"dist":{"tarball":["registry-private"]}}""")]
    [InlineData(true, """{"dist":{"tarball":"https://registry.npmjs.org/archive.tgz","signatures":{}}}""")]
    [InlineData(true, """{"dist":{"tarball":"https://registry.npmjs.org/archive.tgz","signatures":[5]}}""")]
    [InlineData(true, """{"dist":{"tarball":"https://registry.npmjs.org/archive.tgz","signatures":[{"sig":false}]}}""")]
    [InlineData(true, """{"dist":{"tarball":"https://registry.npmjs.org/archive.tgz","signatures":[{"sig":"\uD800"}]}}""")]
    public async Task should_refuse_without_disclosing_registry_metadata(bool npm, string body)
    {
        var files = PackageFixtures.Files();
        var archive = PackageFixtures.Archive(npm ? NpmPackageChannel.Root : OciPackageChannel.Root, files);
        var metadata = Encoding.UTF8.GetBytes(body.Replace("$digest", PackageArtifact.Sha256(archive), StringComparison.Ordinal));
        var entry = npm
            ? PackageFixtures.Entry(archive, files["contract.play"], resolved: "npm:charts")
            : PackageFixtures.Entry(archive, files["contract.play"], digest: PackageArtifact.Sha256(metadata));
        var registry = new FakeRegistry();
        registry.Put(npm ? $"/charts/{entry.Version}" : $"/v2/acme/extension-mail/manifests/{entry.Digest}", metadata);
        registry.Put("/archive.tgz", archive);
        using var http = new HttpClient(registry);
        using var key = PackageFixtures.NewKey();
        var options = new ExtensionPackageOptions();
        options.Allow.Publishers = [entry.Publisher];
        options.Publishers[entry.Publisher] = new() { Keys = [PackageFixtures.Pem(key)] };
        var folder = Directory.CreateTempSubdirectory("stage-malformed-package-");
        try
        {
            var loader = new ExtensionPackageLoader(
                [new NpmPackageChannel(http, options), new OciPackageChannel(new(http, options), options)],
                new(Path.Combine(folder.FullName, "cache")),
                new(options, ProjectExtensionPolicy.None),
                new(PackageFixtures.StageVersion, PackageFixtures.ScreenplayVersion),
                options,
                new(Path.Combine(folder.FullName, "contracts")),
                NullLogger.Instance);

            var result = await loader.Load(ExtensionLock.Empty.With(entry));

            result.Loaded.ShouldBeEmpty();
            var refusal = result.Refusals.Single();
            refusal.Reason.ShouldEqual(PackageRefusalReason.Malformed);
            refusal.Details.Contains("registry-private", StringComparison.Ordinal).ShouldBeFalse();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
