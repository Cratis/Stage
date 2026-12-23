// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

/// <summary>
/// Verifies cleared read-model values against the reference runner.
/// </summary>
public class when_running_a_projection_that_clears_a_property : Specification
{
    SemanticExecutionPlan _plan = null!;
    SemanticSpecificationRunReport _report = null!;

    void Establish() => _plan = when_running_property_keyed_removal_only_projections.Compile(Source);

    async Task Because() => _report = await new SemanticSpecificationExecutor().Run(_plan, SemanticSpecificationSelection.All, new());

    /// <summary>
    /// Compares read-model expectations after clearing a value.
    /// </summary>
    /// <param name="name">The authored specification name.</param>
    /// <param name="expected">The expected outcome in both runners.</param>
    [Theory]
    [InlineData("SetThenClear", SemanticSpecificationOutcome.Passed)]
    [InlineData("ClearThenSet", SemanticSpecificationOutcome.Passed)]
    [InlineData("ClearNeverSet", SemanticSpecificationOutcome.Passed)]
    [InlineData("WrongAfterClear", SemanticSpecificationOutcome.Failed)]
    [InlineData("WrongAfterMultipartClear", SemanticSpecificationOutcome.Failed)]
    [InlineData("ClearWithClock", SemanticSpecificationOutcome.Passed)]
    [InlineData("OnlyAssertSummary", SemanticSpecificationOutcome.Passed)]
    public void should_match_the_reference(string name, SemanticSpecificationOutcome expected)
    {
        var specification = _plan.Specifications.Values.Single(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));
        var reference = new SemanticSpecificationRunner().Run(_plan, specification.Id);
        var result = Result(name);
        reference.Passed.ShouldEqual(expected == SemanticSpecificationOutcome.Passed);
        Assert.True(result.Outcome == expected, $"{result.Outcome}: {result.Unsupported?.Details} {string.Join(';', result.Failures)}");
        result.Failures.Count.ShouldEqual(reference.Failures.Length);
    }

    [Fact]
    void should_project_reached_views_even_when_only_the_summary_is_asserted() => Result("OnlyAssertSummary").Trace!.ReadModels.Count.ShouldEqual(3);

    [Fact]
    void should_name_an_unsupported_construct_in_an_unasserted_view()
    {
        var result = Result("UnsupportedUnassertedView");
        result.Outcome.ShouldEqual(SemanticSpecificationOutcome.Unsupported);
        var refusal = result.Unsupported!;
        refusal.Capability.ShouldEqual(StageExecutionCapability.Projection);
        refusal.Details.ShouldContain("'DetailedProjection'");
        refusal.Details.ShouldContain("'set details.amount'");
        refusal.Details.ShouldContain("'from Detailed' block");
        refusal.Details.ShouldContain("observes reachable event 'Detailed'");
    }

    SemanticSpecificationRunRecord Result(string name) => _report.Results.Single(result => string.Equals(result.Name, name, StringComparison.Ordinal));

    const string Source = """
        type Details
          amount Int
        module Stock
          feature Tracking
            slice StateView Items
              event Assigned
                tenant String
                item String
                note String
              event Cleared
                tenant String
                item String
              event Detailed
                tenant String
                item String
                amount Int
              readmodel Item
                id String key
                note String optional
              projection ItemProjection => Item
                no automap
                from Assigned
                  id = $eventSourceId
                  note = note
                from Cleared
                  id = $eventSourceId
                  clear note
              readmodel TenantItem
                tenant String key
                item String key
                note String optional
              projection TenantItemProjection => TenantItem
                no automap
                from Assigned
                  key
                    tenant = tenant
                    item = item
                  note = note
                from Cleared
                  key
                    tenant = tenant
                    item = item
                  clear note
              readmodel Summary
                id String key
                status String
              projection SummaryProjection => Summary
                no automap
                from Cleared
                  id = $eventSourceId
                  status = "available"
                from Detailed
                  id = $eventSourceId
                  status = "detailed"
              readmodel DetailedItem
                tenant String key
                item String key
                details Details optional
              projection DetailedProjection => DetailedItem
                no automap
                from Detailed
                  key
                    tenant = tenant
                    item = item
                  details.amount = amount
              specification SetThenClear
                given Assigned
                  for "one"
                  tenant = "north"
                  item = "one"
                  note = "checked out"
                when append Cleared
                  for "one"
                  tenant = "north"
                  item = "one"
                then readmodel Item
                  id = "one"
                  note = null
                then readmodel TenantItem
                  tenant = "north"
                  item = "one"
                  note = null
              specification ClearThenSet
                given Assigned
                  for "one"
                  tenant = "north"
                  item = "one"
                  note = "checked out"
                given Cleared
                  for "one"
                  tenant = "north"
                  item = "one"
                when append Assigned
                  for "one"
                  tenant = "north"
                  item = "one"
                  note = "reassigned"
                then readmodel Item
                  id = "one"
                  note = "reassigned"
                then readmodel TenantItem
                  tenant = "north"
                  item = "one"
                  note = "reassigned"
              specification ClearNeverSet
                when append Cleared
                  for "one"
                  tenant = "north"
                  item = "one"
                then readmodel Item
                  id = "one"
                  note = null
                then readmodel TenantItem
                  tenant = "north"
                  item = "one"
                  note = null
              specification WrongAfterClear
                given Assigned
                  for "one"
                  tenant = "north"
                  item = "one"
                  note = "checked out"
                when append Cleared
                  for "one"
                  tenant = "north"
                  item = "one"
                then readmodel Item
                  id = "one"
                  note = "checked out"
              specification WrongAfterMultipartClear
                given Assigned
                  for "one"
                  tenant = "north"
                  item = "one"
                  note = "checked out"
                when append Cleared
                  for "one"
                  tenant = "north"
                  item = "one"
                then readmodel TenantItem
                  tenant = "north"
                  item = "one"
                  note = "checked out"
              specification OnlyAssertSummary
                given Assigned
                  for "one"
                  tenant = "north"
                  item = "one"
                  note = "checked out"
                when append Cleared
                  for "one"
                  tenant = "north"
                  item = "one"
                then readmodel Summary
                  id = "one"
                  status = "available"
              specification UnsupportedUnassertedView
                when append Detailed
                  for "one"
                  tenant = "north"
                  item = "one"
                  amount = 3
                then readmodel Summary
                  id = "one"
                  status = "detailed"
            slice StateView ClockedItems
              event ClockedAssigned
                note String
              event ClockedCleared
              readmodel ClockedItem
                id String key
                note String optional
                clearedAt DateTime optional
              projection ClockedItemProjection => ClockedItem
                no automap
                from ClockedAssigned
                  id = $eventSourceId
                  note = note
                from ClockedCleared
                  id = $eventSourceId
                  clear note
                  clearedAt = $eventContext.occurred
              specification ClearWithClock
                given clock "2026-07-01T00:00:00Z"
                given ClockedAssigned
                  for "one"
                  note = "in use"
                given ClockedCleared
                  for "one"
                then readmodel ClockedItem
                  id = "one"
                  note = null
                  clearedAt = "2026-07-01T00:00:00Z"
        """;
}
