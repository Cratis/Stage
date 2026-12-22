// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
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
              command RecordMeasured
                id String identifier
                start Decimal
                length Decimal
                produces CallerRecorded
                  for id
                  department = $identity.department
                  site = $identity.site
                produces when start - length <= 0
                  EntryRecorded
                    for id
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
              specification OverflowingAfterAnAbsentDetail
                when RecordMeasured
                  id = "overflow"
                  start = -50000000000000000000000000000
                  length = 50000000000000000000000000000
                then error "Identity detail 'department' is absent for this caller."
            slice Automation FollowUp
              command ReportEntry
                entryId EntryId generated identifier
                produces when entryId != "00000000-0000-0000-0000-000000000000"
                  EntryReported
                    for entryId
                    department = $identity.department
              event EntryReported
                department String
              reaction Reporter
                runs as system
                when EntryReported
                  invokes RecordNotice
                    id = department
              specification InvokingFromAnUnpinnedEntry
                given caller
                  authenticated
                  claim "department" = "North"
                when ReportEntry
                then invokes RecordNotice
                  id = "North"
            slice StateChange Notice
              command RecordNotice
                id String identifier
                produces NoticeRecorded
                  for id
                  text = id
              event NoticeRecorded
                text String
        """;

    const string Agreeing = """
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
              event CallerRecorded
                department String
                site String
              specification RefusingOneAbsentDetailBeforeAnother
                when RecordCaller
                  id = "anonymous"
                then error "Identity detail 'department' is absent for this caller."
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
    [Fact] void should_refuse_arithmetic_that_fails_after_an_absent_detail() => _refusals.Any(message => message.Contains("'OverflowingAfterAnAbsentDetail'", StringComparison.Ordinal) && message.Contains("condition arithmetic", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_refuse_an_invocation_from_an_unpinned_generated_value() => _refusals.Any(message => message.Contains("'InvokingFromAnUnpinnedEntry'", StringComparison.Ordinal) && message.Contains("does not supply", StringComparison.Ordinal)).ShouldBeTrue();

    [Fact]
    void should_render_the_error_both_report_first()
    {
        var plan = invoice_model.Plan(invoice_model.Compile(Agreeing));
        Assert.True(plan.Success, string.Join('\n', plan.Diagnostics));
        plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal))
            .Select(artifact => Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))
            .Count(code => code.Contains("when_refusing_one_absent_detail_before_another", StringComparison.Ordinal) && code.Contains("Identity detail 'department' is absent for this caller.", StringComparison.Ordinal))
            .ShouldEqual(1);
    }
}
