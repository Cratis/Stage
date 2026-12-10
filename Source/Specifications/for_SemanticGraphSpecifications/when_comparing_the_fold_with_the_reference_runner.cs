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
    [Fact]
    public void should_decide_every_golden_graph_specification_as_the_reference_runner_does()
    {
        var compared = 0;
        foreach (var version in EsmGoldenVectors.Versions)
        {
            var model = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(version).Bytes.AsSpan());
            compared += Compare(model);
        }

        compared.ShouldBeGreaterThan(0);
    }

    static int Compare(ExecutableSemanticModel model)
    {
        var application = model.Application;
        if (application.GraphSpecifications.IsDefaultOrEmpty) return 0;

        var reference = SemanticGraphRunner.RunAll(model).ToDictionary(result => (result.Owner, result.Name));
        var compared = 0;
        foreach (var specification in application.GraphSpecifications.Where(SemanticGraphFold.Decides))
        {
            SemanticGraphFold.Decide(application, specification).ShouldEqual(reference[(specification.Owner, specification.Name)].Failures);
            compared++;
        }

        return compared;
    }
}
