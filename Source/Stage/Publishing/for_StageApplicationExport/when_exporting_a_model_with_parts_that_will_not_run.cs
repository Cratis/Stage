// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Publishing.for_StageApplicationExport;

public class when_exporting_a_model_with_parts_that_will_not_run : given.an_exportable_model
{
    const string WithQuery = """
        concept Name : String
          validate csharp
            ```csharp
            yield break;
            ```
        module Work
          feature Items
            slice StateView View
              readmodel Snapshot
                id Name key
              query SnapshotById => Snapshot?
                by id Name
        """;

    const string WithReaction = """
        trigger BatchRequested
          batchId String
        module Work
          feature Processing
            slice StateChange Register
              command RegisterBatch
                batchId String identifier
                produces BatchRegistered
                  for batchId
                  batchId = batchId
              event BatchRegistered
                batchId String
            slice Automation Batches
              command FinishBatch
                batchId String identifier
                produces BatchFinished
                  for batchId
                  batchId = batchId
              event BatchFinished
                batchId String
              reaction ProcessBatch
                when BatchRequested
                  batchId
                  invokes FinishBatch
                    batchId = batchId
        """;

    StageApplicationPackage _plain = null!;
    StageUnsupportedPart _query = null!;
    StageUnsupportedPart _reaction = null!;

    void Because()
    {
        _plain = StageApplicationExport.Export(Request());
        _query = Export(WithQuery).UnsupportedParts.Single(part => part.Kind == "query");
        _reaction = Export(WithReaction).UnsupportedParts.Single(part => part.Kind == "reaction");
    }

    StageApplicationPackage Export(string source) =>
        StageApplicationExport.Export(Request() with { ModelFiles = new Dictionary<string, string> { ["shop.play"] = Secured, ["work.play"] = source } });

    [Fact] void should_report_nothing_for_a_model_that_runs_in_full() => _plain.UnsupportedParts.ShouldBeEmpty();
    [Fact] void should_name_the_query() => _query.Name.ShouldEqual("SnapshotById");
    [Fact] void should_say_why_the_query_does_not_run() => _query.Reason.ShouldContain("Code validations on query arguments");
    [Fact] void should_not_expect_the_published_host_to_run_the_query() => _query.MayRunWhenPublished.ShouldBeFalse();
    [Fact] void should_name_the_reaction() => _reaction.Name.ShouldEqual("ProcessBatch");
    [Fact] void should_say_why_the_reaction_does_not_run() => _reaction.Reason.ShouldContain("Not executed at runtime");
    [Fact] void should_not_expect_the_published_host_to_run_the_reaction() => _reaction.MayRunWhenPublished.ShouldBeFalse();
}
