// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Specifications.for_SemanticGraphSpecifications;

public class when_comparing_the_fold_with_the_reference_runner : Specification
{
    int _compared;
    int _withQueries;
    int _collecting;

    void Establish()
    {
        foreach (var version in EsmGoldenVectors.Versions)
        {
            var model = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(version).Bytes.AsSpan());
            var application = model.Application;
            if (application.GraphSpecifications.IsDefaultOrEmpty) continue;

            var reference = SemanticGraphRunner.RunAll(model).ToDictionary(result => (result.Owner, result.Name));
            foreach (var specification in application.GraphSpecifications)
            {
                SemanticGraphFold.Decide(application, specification).ShouldEqual(reference[(specification.Owner, specification.Name)].Failures);
                _compared++;
                if (!specification.ThenQueries.IsDefaultOrEmpty)
                {
                    _withQueries++;
                    if (application.GraphQueries.Any(query => !query.Collects.IsDefaultOrEmpty)) _collecting++;
                }
            }
        }
    }

    [Fact] void should_have_decided_every_golden_graph_specification_as_the_reference_runner_does() => _compared.ShouldBeGreaterThan(0);

    [Fact] void should_have_covered_specifications_that_expect_query_results() => _withQueries.ShouldBeGreaterThan(0);

    [Fact] void should_have_covered_specifications_of_applications_with_collecting_queries() => _collecting.ShouldBeGreaterThan(0);
}
