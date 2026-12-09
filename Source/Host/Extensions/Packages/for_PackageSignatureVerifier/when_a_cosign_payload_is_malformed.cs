// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Host.Extensions.Packages.given;
using Xunit;

namespace Cratis.Stage.Host.Extensions.Packages.for_PackageSignatureVerifier;

public class when_a_cosign_payload_is_malformed
{
    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"critical":null}""")]
    [InlineData("""{"critical":{"image":[]}}""")]
    [InlineData("""{"critical":{"image":{"docker-manifest-digest":12}}}""")]
    public void should_refuse_even_when_the_publisher_signed_it(string json)
    {
        using var key = PackageFixtures.NewKey();
        var signature = PackageFixtures.Sign(key, Encoding.UTF8.GetBytes(json));

        var verdict = PackageSignatureVerifier.Verify([signature], [PackageFixtures.Pem(key)], payload => PackageSignatureVerifier.PayloadNamesDigest(payload, PackageArtifact.Sha256([1])));

        verdict.ShouldEqual(SignatureVerdict.Invalid);
    }
}
