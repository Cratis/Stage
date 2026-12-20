// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_reaction_ability_specifications : Specification
{
    SemanticExecutionPlan _plan = null!;

    void Establish()
    {
        var model = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(51).Bytes.AsSpan());

        // The golden also exercises workflow, state-entry and graph constructs outside this specification surface.
        var application = model.Application with
        {
            Modules = [model.Application.Modules.Single(module => module.Name == "Shipping")],
            Agents = null,
            Graphs = [],
            GraphProjections = [],
            GraphQueries = [],
            GraphSpecifications = [],
            Policies = [],
            StateMachines = [],
            Workflows = []
        };
        _plan = SemanticExecutionPlan.Compile(ExecutableSemanticModel.Create(model.LanguageVersion, model.SemanticVersion, application), []).Plan;
    }

    [Theory]
    [InlineData("TheCarrierReturnsATrackingNumber")]
    [InlineData("TheCarrierHasNoCapacity")]
    [InlineData("TheCarrierFails")]
    public async Task should_verify_the_selected_outcome_and_expected_invocations(string name)
    {
        var specification = _plan.Specifications.Values.Single(specification => specification.Name == name);

        var report = await new SemanticSpecificationExecutor().Run(_plan, new([specification.Id]), new());
        var result = report.Results.Single();

        Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed, $"{result.Outcome}: {result.Unsupported?.Details} {string.Join(';', result.Failures)}");
    }
}
