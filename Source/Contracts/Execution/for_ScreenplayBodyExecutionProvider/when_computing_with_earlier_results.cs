// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Contracts.Execution.for_ScreenplayBodyExecutionProvider;

public class when_computing_with_earlier_results : Specification
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    async Task should_bind_earlier_fields_by_declared_node_and_name(bool hasPrior)
    {
        const string source = "return new { score = 4 };";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
        var requirement = new SemanticImplementationRequirement(SemanticImplementationRole.WorkflowCompute, default!, null, "csharp", null, hash, null!)
        {
            RequirementId = "risk"
        };
        var body = new SemanticImplementationBody(requirement, source);
        var worker = Substitute.For<IBodyWorkerClient>();
        var shape = new BodyComputeShape(
            "Review",
            "Risk",
            false,
            [new("AssessScore", "Assess", "score")],
            ["next"],
            [new("score", SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.WholeNumber))]);
        var entry = new BodyUnitEntry("risk", "WorkflowCompute", true) { BodySha256 = hash, Compute = shape };
        await using var provider = new ScreenplayBodyExecutionProvider(new("revision", [entry]), worker);
        BodyEvaluationRequest? sent = null;
        var computed = new BodyEvaluation("computed")
        {
            Compute = new("next", [new("score", SemanticValueWire.Write(SemanticValue.Number(4)))])
        };
        worker.ComputeAsync(Arg.Do<BodyEvaluationRequest>(request => sent = request), Arg.Any<CancellationToken>()).Returns(computed);
        var earlier = ImmutableDictionary<string, ImmutableArray<SemanticAbilityFieldValue>>.Empty
            .Add("Other", [new("score", SemanticValue.Number(99))]);
        if (hasPrior) earlier = earlier.Add("Assess", [new("score", SemanticValue.Number(7))]);
        var context = new SemanticComputeContext("Review", "Risk", null, null, null, earlier, null, null);

        var result = await provider.ComputeAsync(body, context, CancellationToken.None);

        result.Outlet.ShouldEqual("next");
        Assert.NotNull(sent);
        SemanticValueWire.Read(sent.Members["AssessScore"]).ShouldEqual(hasPrior ? SemanticValue.Number(7) : SemanticValue.Null);
    }
}
