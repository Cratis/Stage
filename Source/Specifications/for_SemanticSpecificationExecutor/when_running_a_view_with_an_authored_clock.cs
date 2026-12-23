// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_a_view_with_an_authored_clock : Specification
{
    SemanticExecutionPlan _plan = null!;
    SemanticSpecificationRunOptions _options = null!;
    SemanticSpecificationRunReport _report = null!;

    void Establish()
    {
        _plan = when_running_property_keyed_removal_only_projections.Compile(Source);
        _options = new() { Clock = new FixedSemanticClock(new DateTimeOffset(2028, 1, 1, 0, 0, 0, TimeSpan.Zero)) };
    }

    async Task Because() => _report = await new SemanticSpecificationExecutor().Run(_plan, SemanticSpecificationSelection.All, _options);

    [Theory]
    [InlineData("FromMapping", SemanticSpecificationOutcome.Passed)]
    [InlineData("EveryMapping", SemanticSpecificationOutcome.Passed)]
    [InlineData("ChildMapping", SemanticSpecificationOutcome.Passed)]
    [InlineData("ById", SemanticSpecificationOutcome.Passed)]
    [InlineData("AppendedMapping", SemanticSpecificationOutcome.Passed)]
    [InlineData("CommandMapping", SemanticSpecificationOutcome.Passed)]
    [InlineData("WrongTime", SemanticSpecificationOutcome.Failed)]
    [InlineData("WrongTimeAfterAppend", SemanticSpecificationOutcome.Failed)]
    public void should_match_the_reference_using_the_authored_clock(string name, SemanticSpecificationOutcome expected)
    {
        var result = _report.Results.Single(result => result.Name == name);
        var specification = _plan.Specifications.Values.Single(candidate => candidate.Name == name);
        var reference = new SemanticSpecificationRunner().Run(_plan, specification.Id);
        reference.Passed.ShouldEqual(expected == SemanticSpecificationOutcome.Passed);
        Assert.True(result.Outcome == expected, $"{result.Outcome}: {result.Unsupported?.Details} {string.Join(';', result.Failures)}");
    }

    [Theory]
    [InlineData("Unclocked")]
    [InlineData("UnclockedAppend")]
    public void should_refuse_a_missing_clock_instead_of_using_the_options_clock(string name)
    {
        var result = _report.Results.Single(result => result.Name == name);
        result.Outcome.ShouldEqual(SemanticSpecificationOutcome.Unsupported);
        result.Unsupported!.Capability.ShouldEqual(StageExecutionCapability.Projection);
    }

    const string Source = """
        type Entry
          code String
          detailedAt DateTime
        module Stock
          feature Tracking
            slice StateChange Changes
              command Add
                id String identifier
                produces Added
                  for id
              event Added
              specification CommandMapping
                given clock "2026-07-01T00:00:00Z"
                given Added
                  for "one"
                when Add
                  id = "two"
                then Added
                  for "two"
                then readmodel Item
                  id = "one"
                  addedAt = "2026-07-01T00:00:00Z"
                then readmodel Item
                  id = "two"
                  addedAt = "2026-07-01T00:00:00Z"
              command RecordDetails
                id String identifier
                code String
                produces Detailed
                  for id
                  code = code
              event Detailed
                code String
            slice StateView Items
              readmodel Item
                id String key
                addedAt DateTime optional
              projection ItemsProjection => Item
                from Added
                  id = $eventSourceId
                  set once addedAt = $eventContext.occurred
              query ItemById => Item optional
                by id String
              specification FromMapping
                given clock "2026-07-01T00:00:00Z"
                given Added
                  for "one"
                given Added
                  for "two"
                then readmodel Item
                  id = "one"
                  addedAt = "2026-07-01T00:00:00Z"
                then readmodel Item
                  id = "two"
                  addedAt = "2026-07-01T00:00:00Z"
              specification ById
                given clock "2026-07-01T00:00:00Z"
                given Added
                  for "one"
                then query ItemById
                  arguments
                    id = "one"
                  result
                    id = "one"
                    addedAt = "2026-07-01T00:00:00Z"
              specification WrongTime
                given clock "2026-07-01T00:00:00Z"
                given Added
                  for "one"
                then readmodel Item
                  id = "one"
                  addedAt = "2026-07-02T00:00:00Z"
              specification AppendedMapping
                given clock "2026-07-01T00:00:00Z"
                given Added
                  for "one"
                when append Added
                  for "two"
                then readmodel Item
                  id = "one"
                  addedAt = "2026-07-01T00:00:00Z"
                then readmodel Item
                  id = "two"
                  addedAt = "2026-07-01T00:00:00Z"
              specification WrongTimeAfterAppend
                given clock "2026-07-01T00:00:00Z"
                when append Added
                  for "one"
                then readmodel Item
                  id = "one"
                  addedAt = "2026-07-02T00:00:00Z"
              specification UnclockedAppend
                when append Added
                  for "one"
                then readmodel Item
                  id = "one"
                  addedAt = "2028-01-01T00:00:00Z"
              specification Unclocked
                given Added
                  for "one"
                then readmodel Item
                  id = "one"
                  addedAt = "2028-01-01T00:00:00Z"
            slice StateView EveryItem
              readmodel ObservedItem
                id String key
                observedAt DateTime
              projection ObservedProjection => ObservedItem
                from Added
                  id = $eventSourceId
                every
                  observedAt = $eventContext.occurred
              specification EveryMapping
                given clock "2026-07-01T00:00:00Z"
                given Added
                  for "one"
                then readmodel ObservedItem
                  id = "one"
                  observedAt = "2026-07-01T00:00:00Z"
            slice StateView Collections
              readmodel Collection
                id String key
                entries Entry[]
              projection CollectionProjection => Collection
                from Added
                  id = $eventSourceId
                children entries identified by code
                  from Detailed key code
                    parent $eventSourceId
                    code = code
                    detailedAt = $eventContext.occurred
              specification ChildMapping
                given clock "2026-07-01T00:00:00Z"
                given Added
                  for "one"
                given Detailed
                  for "one"
                  code = "detail"
                then readmodel Collection
                  id = "one"
                  entries
                    item
                      code = "detail"
                      detailedAt = "2026-07-01T00:00:00Z"
        """;
}
