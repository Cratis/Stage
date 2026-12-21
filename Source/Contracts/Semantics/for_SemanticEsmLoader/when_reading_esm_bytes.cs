// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Semantics.for_SemanticEsmLoader;

public class when_reading_esm_bytes
{
    [Fact]
    public void should_load_an_exact_pair_for_execution()
    {
        var bytes = ModelBytes();
        var result = SemanticEsmLoader.Load(bytes, new(1, 0, 0));

        result.Success.ShouldBeTrue();
        result.Diagnostics.ShouldBeEmpty();
        var loaded = result.Loaded!;
        var received = loaded.ReceivedDocument!;
        loaded.Plan.ShouldNotBeNull();
        received.Revision.ShouldEqual(loaded.Model.Revision);
        received.CopyBytes().SequenceEqual(bytes).ShouldBeTrue();
    }

    [Theory]
    [InlineData("malformed")]
    [InlineData("bad revision")]
    [InlineData("noncanonical")]
    [InlineData("outside caller range")]
    [InlineData("oversize")]
    public void should_refuse_invalid_esm_with_a_loading_error(string failure)
    {
        var canonical = ModelBytes();
        var bytes = failure switch
        {
            "malformed" => "{"u8.ToArray(),
            "bad revision" => WithIncorrectRevision(canonical),
            "noncanonical" => [.. canonical, (byte)'\n'],
            "oversize" => new byte[8_388_609],
            _ => canonical
        };
        var range = failure == "outside caller range" ? new EsmAdmissionRange(1, 1, 1) : new EsmAdmissionRange(1, 0, 1);

        var result = SemanticEsmLoader.Load(bytes, range);

        result.Loaded.ShouldBeNull();
        var diagnostic = result.Errors.Single();
        diagnostic.Code.ShouldEqual("STAGE-PLAN-033");
        diagnostic.Severity.ShouldEqual(DiagnosticSeverity.Error);
    }

    static byte[] WithIncorrectRevision(byte[] canonical)
    {
        using var document = JsonDocument.Parse(canonical);
        var revision = document.RootElement.GetProperty("revision").GetString()!;
        return Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(canonical).Replace(revision, $"rev1:{new string('0', 64)}", StringComparison.Ordinal));
    }

    static byte[] ModelBytes()
    {
        var address = SemanticAddress.ForApplication(ApplicationIdentity.Create("Orders"));
        var application = new SemanticApplication(SemanticId.Create(address), "Orders", [], [], []);
        return SemanticModelSerializer.Serialize(ExecutableSemanticModel.Create(LanguageVersion.V1, SemanticVersion.V1, application));
    }
}
