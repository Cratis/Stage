// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Lifecycles;
using Cratis.Stage.Contracts.Lifecycles.for_LifecycleAdmission.given;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Xunit;

namespace Cratis.Stage.Specifications.for_SemanticLifecycleSpecifications;

public class when_a_lifecycle_specification_depends_on_a_state_entry_body : Specification
{
    SemanticSpecificationRunRecord _result = null!;

    async Task Because()
    {
        var source = a_lifecycle_source.RenderableSource.Replace(
            "  state Sent\n",
            "  state Sent\n    entering\n      ```csharp\n      return Empty;\n      ```\n",
            StringComparison.Ordinal);
        var plan = a_lifecycle_source.Plan(source);
        var report = await new SemanticSpecificationExecutor().Run(plan, new([plan.Model.Application.Id]), new());
        _result = report.Results.Single(result => result.Name == "AnOverdueInvoiceIsOverdue");
    }

    [Fact]
    void should_refuse_instead_of_passing_without_the_entry_effect()
    {
        _result.Outcome.ShouldEqual(SemanticSpecificationOutcome.Unsupported);
        Assert.StartsWith($"{LifecycleCodes.StateEntryBody}:", _result.Unsupported?.Details, StringComparison.Ordinal);
    }
}
