// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Contracts.Execution.for_ScreenplayBodyExecutionProvider;

public class when_handling : Specification
{
    const string Source = "return null;";

    [Fact]
    async Task should_return_the_payloads_the_worker_produced()
    {
        var payloads = SemanticValue.Array([SemanticValue.Composite([])]);
        BodyEvaluationRequest? sent = null;
        var result = await Handle(new BodyEvaluation("produced", SemanticValueWire.Write(payloads)), Hash(), request => sent = request);
        result.Diagnostic.ShouldBeNull();
        result.Payloads.Length.ShouldEqual(1);
        Assert.Equal(["Command"], [.. sent!.Members.Keys]);
    }

    [Theory]
    [InlineData("faulted")]
    [InlineData("exceeded-time")]
    [InlineData("refused")]
    [InlineData("not-an-array")]
    [InlineData("malformed")]
    async Task should_be_unsupported_when_the_worker_cannot_produce_events(string outcome)
    {
        var verdict = outcome switch
        {
            "not-an-array" => new BodyEvaluation("produced", SemanticValueWire.Write(SemanticValue.Text("one"))),
            "malformed" => new BodyEvaluation("produced", JsonSerializer.SerializeToElement(new { kind = "unknown" })),
            _ => new BodyEvaluation(outcome)
        };
        var result = await Handle(verdict, Hash());
        Assert.NotNull(result.Diagnostic);
        result.Payloads.IsDefault.ShouldBeTrue();
    }

    [Fact]
    async Task should_refuse_a_body_that_changed_since_compile()
    {
        var calls = 0;
        var result = await Handle(new BodyEvaluation("produced"), "changed", _ => calls++);
        Assert.NotNull(result.Diagnostic);
        calls.ShouldEqual(0);
    }

    static async Task<SemanticCommandBodyResult> Handle(BodyEvaluation verdict, string compiledHash, Action<BodyEvaluationRequest>? sent = null)
    {
        var worker = Substitute.For<IBodyWorkerClient>();
        worker.HandleAsync(Arg.Do<BodyEvaluationRequest>(request => sent?.Invoke(request)), Arg.Any<CancellationToken>()).Returns(verdict);
        await using var provider = new ScreenplayBodyExecutionProvider(new("revision", [new("handler", "CommandHandler", true) { BodySha256 = compiledHash }]), worker);
        var body = new SemanticImplementationBody(new(SemanticImplementationRole.CommandHandler, default!, null, "csharp", null, Hash(), null!) { RequirementId = "handler" }, Source);
        var context = new SemanticCommandContext((SemanticCompositeValue)SemanticValue.Composite([]), null, null, null, null, null);
        return await provider.HandleAsync(body, context, CancellationToken.None);
    }

    static string Hash() => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Source))).ToLowerInvariant();
}
