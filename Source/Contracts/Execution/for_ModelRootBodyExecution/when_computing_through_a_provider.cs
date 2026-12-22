// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Contracts.Execution.for_ModelRootBodyExecution;

public class when_computing_through_a_provider : given.a_model_root
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    async Task should_run_only_the_verified_body(bool changed)
    {
        var body = Body with { Requirement = Body.Requirement with { Role = SemanticImplementationRole.WorkflowCompute } };
        var unit = Manifest.Entries[0] with
        {
            Role = "WorkflowCompute",
            Compute = new("Review", "Score", false, [], ["High"], [new("score", SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.WholeNumber))])
        };
        compiler.CompileAsync(root, Arg.Any<CancellationToken>()).Returns(Manifest with { Entries = [unit] });
        worker.ComputeAsync(Arg.Any<BodyEvaluationRequest>(), Arg.Any<CancellationToken>()).Returns(new BodyEvaluation("computed")
        {
            Compute = new("High", [new("score", SemanticValueWire.Write(SemanticValue.Number(80)))])
        });
        Create();
        await using var provider = await execution.CreateAsync(
            application,
            new Dictionary<string, SemanticImplementationBody> { [unit.RequirementId] = body },
            CancellationToken.None);
        var context = new SemanticComputeContext(
            "Review",
            "Score",
            null,
            null,
            null,
            ImmutableDictionary.Create<string, ImmutableArray<SemanticAbilityFieldValue>>(),
            null,
            null);

        var result = await provider.ComputeAsync(changed ? body with { Content = "return false;" } : body, context, CancellationToken.None);

        if (changed)
        {
            result.Diagnostic.ShouldNotBeNull();
            await worker.DidNotReceive().ComputeAsync(Arg.Any<BodyEvaluationRequest>(), Arg.Any<CancellationToken>());
        }
        else
        {
            result.Outlet.ShouldEqual("High");
            result.Returned.Single().ShouldEqual(new SemanticAbilityFieldValue("score", SemanticValue.Number(80)));
        }
    }
}
