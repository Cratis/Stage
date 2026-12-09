// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Commands;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticCommandOutcome;

public class when_mapping_members : Specification
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void should_forward_the_members_of_the_rejection(bool withFailures)
    {
        var rejected = new SemanticRejected(SemanticWorld.Empty, SemanticRejectionCategory.Contract, null, "Command property 'count' expects Int.")
        {
            Members = ["count"],
            ValidationFailures = withFailures ? [new("Command property 'count' expects Int.", SemanticValidationSeverity.Error) { Members = ["count"] }] : []
        };

        var result = SemanticCommandOutcome.Map(rejected, CorrelationId.NotSet, null, "command-1");

        result.ValidationResults.Single().Members.ShouldContainOnly(["count"]);
    }
}
