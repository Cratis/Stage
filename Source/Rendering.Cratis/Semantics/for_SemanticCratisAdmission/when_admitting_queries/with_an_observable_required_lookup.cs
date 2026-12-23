// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticCratisAdmission.when_admitting_queries;

public class with_an_observable_required_lookup : given.a_query_shape
{
    void Establish() => Configure(SemanticQueryCardinality.One, SemanticQueryDelivery.Live, true);
    void Because() => Evaluate();

    [Fact]
    void should_record_a_placeholder_for_the_query() =>
        Assert.Contains(_diagnostics, diagnostic => diagnostic.Code == "STAGE-DEGRADE-002" && diagnostic.Artifact == _query.Id);
}
