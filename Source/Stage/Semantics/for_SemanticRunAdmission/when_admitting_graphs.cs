// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Semantics.for_SemanticRunAdmission.given;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticRunAdmission;

public class when_admitting_graphs : Specification
{
    ExecutableSemanticModel _graphs = null!;
    ExecutableSemanticModel _queried = null!;
    ExecutableSemanticModel _clock = null!;
    ExecutableSemanticModel _plain = null!;

    void Establish()
    {
        _graphs = a_model_at_an_esm_pair.From(38, 0, application => application with
        {
            Graphs = [new("Organization", [new("Person", [new("personId", SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Uuid), true)])], [])]
        });
        _queried = a_model_at_an_esm_pair.From(38, 0, application => application with
        {
            Graphs = _graphs.Application.Graphs,
            GraphQueries = [new("Everyone", "Organization", default, default, default, [], [], [], [])]
        });
        _clock = a_model_at_an_esm_pair.From(38, 0, application => application with { ContextMembers = ["tenant"] });
        _plain = a_model_at_an_esm_pair.From(38, 0);
    }

    [Fact] void should_run_the_v38_pair() => SemanticRunAdmission.SupportsRun(_graphs).ShouldBeTrue();
    [Fact] void should_read_a_graph_without_queries_back() => SemanticRunAdmission.ModelFeatures(_graphs).ShouldBeEmpty();
    [Fact] void should_say_that_graph_queries_are_not_read_back() => SemanticRunAdmission.ModelFeatures(_queried).Single().Details.ShouldContain($"{SemanticRunAdmission.GraphsNotProjected}:");
    [Fact] void should_attribute_it_to_the_application() => SemanticRunAdmission.ModelFeatures(_queried).Single().Artifact.ShouldEqual(_queried.Application.Id.ToString());
    [Fact] void should_not_let_it_block_the_model() => SemanticRunAdmission.RunsAround(_queried.Application, SemanticRunAdmission.ModelFeatures(_queried).Single()).ShouldNotBeNull();
    [Fact] void should_not_block_the_model_with_it() => SemanticRunAdmission.BlockingModelFeatures(_queried.Application).ShouldBeEmpty();
    [Fact] void should_say_nothing_about_a_model_without_graphs() => SemanticRunAdmission.ModelFeatures(_plain).ShouldBeEmpty();
    [Fact] void should_admit_context_calendar_declarations_in_a_v38_model() => SemanticRunAdmission.ModelFeatures(_clock).ShouldBeEmpty();
}
