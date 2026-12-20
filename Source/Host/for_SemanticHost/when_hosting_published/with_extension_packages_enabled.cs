// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Extensions;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Activation;
using Cratis.Stage.Host.Extensions.Packages;
using Cratis.Stage.Host.Extensions.Packages.given;
using Cratis.Stage.Host.Published;
using Cratis.Stage.Publishing;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost.when_hosting_published;

public class with_extension_packages_enabled : given.a_semantic_host
{
    async Task Establish()
    {
        var files = PackageFixtures.Files(contract: """
            extension Mail
              display name "Mail"
              description "Sends mail"
              icon "assets/icon.svg"
              frontend "frontend/index.js"
            """);
        var archive = PackageFixtures.Archive(NpmPackageChannel.Root, files);
        var entry = PackageFixtures.Entry(archive, files["contract.play"], resolved: "npm:acme-mail");
        var cache = new ExtensionPackageCache(Path.Combine(_directory, "cache"));
        cache.Store(entry.Digest, new PackageArtifact(new Dictionary<string, byte[]> { ["tarball.tgz"] = archive }));
        await File.WriteAllTextAsync(Path.Combine(_directory, ExtensionLock.FileName), ExtensionLock.Empty.With(entry).Format());
        _arguments =
        [
            "--Stage:Extensions:HostPort=50001",
            $"--Stage:Extensions:Packages:Allow:Publishers:0={entry.Publisher}",
            $"--Stage:Extensions:Packages:CacheDirectory={cache.Root}",
            "--Stage:Extensions:Packages:RequireSignatures=false",
            "--Stage:Extensions:Packages:NpmRegistry=http://127.0.0.1:0"
        ];
    }

    Task Because()
    {
        var manifest = new PackageManifest(1, "App", "app", "1.0.0", "1.0.0", "pub-1", "sha256:0", false, new AuthenticationRequirements(true, [], [], [], false), []);
        var options = new PublishedOptions("/package", "mongodb://localhost", "TrustedProxy", ["127.0.0.1"], "app.example", false, null, null);
        return BuildHost(new PublishedPackage("/package", manifest), options, StageHostMode.Published);
    }

    [Fact] void should_admit_the_application() => _refused.ShouldBeFalse();
    [Fact] void should_serve_extension_assets() => _patterns.ShouldContain($"{ExtensionPackageEndpoints.AssetsRoute}/{{id}}/{{**path}}");
    [Fact] void should_not_expose_screen_activation() => _patterns.Any(pattern => pattern.StartsWith(ExtensionActivationEndpoints.ScreensRoute, StringComparison.Ordinal)).ShouldBeFalse();
}
