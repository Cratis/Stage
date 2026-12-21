// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics.Graphs.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Graphs.for_SemanticGraphAdmission;

public class when_checking_graph_specifications_over_shared_elements : Specification
{
    ImmutableArray<ArtifactRenderDiagnostic> _sharedNode;
    ImmutableArray<ArtifactRenderDiagnostic> _sharedEdge;
    ImmutableArray<ArtifactRenderDiagnostic> _unambiguous;

    void Because()
    {
        var request = a_seeded_graph_model.Request(a_seeded_graph_model.Source);
        var application = request.Model.Application;
        var organization = application.Graphs.Single();
        var specification = application.GraphSpecifications.Single(candidate => candidate.Name == "KeepingASeededGraph");
        var person = organization.Nodes.Single(node => node.Label == "Person");
        var sharedNodeApplication = application with { Graphs = [organization, organization with { Name = "Social", Nodes = [person], Edges = [] }] };
        var sharedEdgeApplication = application with { Graphs = [organization, organization with { Name = "Social" }] };

        _sharedNode = Check(request, sharedNodeApplication, WithElements(specification, "Person"));
        _sharedEdge = Check(request, sharedEdgeApplication, WithElements(specification, "MEMBER_OF"));
        _unambiguous = Check(request, sharedNodeApplication, WithElements(specification, "Group", "MEMBER_OF"));
    }

    [Fact]
    void should_refuse_a_specification_over_a_node_label_another_graph_declares() =>
        _sharedNode.ShouldContain(diagnostic => diagnostic.Code == SemanticGraphAdmission.Specification &&
            diagnostic.Message.Contains("node 'Person'", StringComparison.Ordinal) && diagnostic.Message.Contains("'Social'", StringComparison.Ordinal));

    [Fact]
    void should_refuse_a_specification_over_an_edge_type_another_graph_declares() =>
        _sharedEdge.ShouldContain(diagnostic => diagnostic.Code == SemanticGraphAdmission.Specification &&
            diagnostic.Message.Contains("edge 'MEMBER_OF'", StringComparison.Ordinal) && diagnostic.Message.Contains("'Social'", StringComparison.Ordinal));

    [Fact]
    void should_report_a_shared_element_once_per_specification() =>
        _sharedNode.Count(diagnostic => diagnostic.Message.Contains("node 'Person'", StringComparison.Ordinal)).ShouldEqual(1);

    [Fact] void should_admit_a_specification_over_elements_only_its_graph_declares() => _unambiguous.ShouldBeEmpty();

    static SemanticGraphSpecification WithElements(SemanticGraphSpecification specification, params string[] names)
    {
        SemanticGraphStep KeepElements(SemanticGraphStep step) =>
            step with { Elements = [.. step.Elements.Where(element => names.Contains(element.Name, StringComparer.Ordinal))] };

        return specification with { GivenGraphs = [.. specification.GivenGraphs.Select(KeepElements)], ThenGraphs = [.. specification.ThenGraphs.Select(KeepElements)] };
    }

    static ImmutableArray<ArtifactRenderDiagnostic> Check(ArtifactRenderRequest request, SemanticApplication application, SemanticGraphSpecification specification)
    {
        var model = ExecutableSemanticModel.Create(request.Model.LanguageVersion, request.Model.SemanticVersion, application with { GraphSpecifications = [specification] });
        return SemanticGraphAdmission.Check(new(request with { Model = model }, new("Organization", "Organization")), chronicleAdmitsGraphs: true);
    }
}
#endif
