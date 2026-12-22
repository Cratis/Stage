// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_an_identity_detail_specification_cannot_agree_with_the_reference : Specification
{
    const string Source = """
        concept EntryId : Uuid
          generate uuid

        identity
          department String from claim "department"
          site String from claim "site"

        module Directory
          feature Registration
            slice StateChange RecordCaller
              command RecordCaller
                id String identifier
                produces CallerRecorded
                  for id
                  department = $identity.department
                  site = $identity.site
              command RecordEntry
                entryId EntryId generated identifier
                produces when entryId != "00000000-0000-0000-0000-000000000000"
                  EntryRecorded
                    for entryId
                    department = $identity.department
              event CallerRecorded
                department String
                site String
              event EntryRecorded
                department String
              specification RefusingOneAbsentDetailBeforeAnother
                when RecordCaller
                  id = "anonymous"
                then error "Identity detail 'department' is absent for this caller."
              specification RefusingAnAbsentAndAnAmbiguousDetail
                given caller
                  authenticated
                  claim "site" = "North"
                  claim "site" = "South"
                when RecordCaller
                  id = "ambiguous"
                then error "An identity detail requires one claim value."
              specification RecordingAnUnpinnedEntry
                given caller
                  authenticated
                  claim "department" = "North"
                when RecordEntry
                then EntryRecorded
                  department = "North"
        """;

    string[] _refusals = [];

    void Because() => _refusals =
    [
        .. invoice_model.Plan(invoice_model.Compile(Source)).Diagnostics
            .Where(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Code == "STAGE-ESM-016")
            .Select(diagnostic => diagnostic.Message)
    ];

    [Fact] void should_admit_failures_both_report_in_the_same_order() => _refusals.Any(message => message.Contains("'RefusingOneAbsentDetailBeforeAnother'", StringComparison.Ordinal)).ShouldBeFalse();
    [Fact] void should_refuse_failures_reported_in_another_order() => _refusals.Any(message => message.Contains("'RefusingAnAbsentAndAnAmbiguousDetail'", StringComparison.Ordinal) && message.Contains("different identity detail first", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_refuse_a_condition_on_an_unpinned_generated_value() => _refusals.Any(message => message.Contains("'RecordingAnUnpinnedEntry'", StringComparison.Ordinal) && message.Contains("does not supply", StringComparison.Ordinal)).ShouldBeTrue();
}
