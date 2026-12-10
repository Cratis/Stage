// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Semantics.for_StageReleaseBaseline.when_checking_release_baseline;

public class and_a_slice_is_excluded : given.a_release_baseline
{
    const string ExcludedSlice = """

            slice StateView Review
              event Reviewed
              readmodel ReviewView
                id String
              query AllReviews => ReviewView[]
                scoped to identity
        """;

    SemanticCompilation _candidate = null!;

    void Establish()
    {
        var source = Source.Replace("value String", "value Bool", StringComparison.Ordinal)
            .Replace("      event Removed", string.Empty, StringComparison.Ordinal) + ExcludedSlice;
        var previous = _workspace.IdentityCatalog;
        var catalog = SemanticIdentityCatalog.Create(
            previous.Application,
            previous.Documents,
            [.. previous.Semantics.Where(assignment => Retained(assignment.Address))],
            [.. previous.EventContracts.Where(assignment => Retained(assignment.Address))]);
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument(Key), Key, "source.play", source);

        var admissible = new SemanticModelCompiler().CompileAdmissible("RecordsApp", SemanticDocumentSet.Create([document], catalog));
        Assert.True(admissible.Compilation.Success, string.Join(Environment.NewLine, admissible.Compilation.Diagnostics));
        Assert.Single(admissible.Exclusions, exclusion => exclusion.Kind == SemanticExclusionKind.Slice);
        _candidate = admissible.Compilation.Value!;
    }

    void Because() => _assessment = StageReleaseBaseline.Check(_candidate, _baseline);

    [Fact] void should_check_the_planned_revision() => (_assessment.Status, _assessment.ModelRevision).ShouldEqual((ReleaseBaselineAssessmentStatus.Checked, _candidate.Model.Revision));
    [Fact] void should_include_changes_to_surviving_schemas() => _assessment.Violations.Single(violation => violation.StoredName == "Recorded").Path.ShouldEqual("$.properties[0].type.primitive");
    [Fact] void should_report_only_genuinely_removed_revisions() => _assessment.Violations.Where(violation => violation.Kind == "BaselinedRevisionMissing").Select(violation => violation.StoredName).ShouldContainOnly("Removed");

    static bool Retained(SemanticAddress address) => !address.Parts.Any(part =>
        (part.Kind == SemanticAddressPartKind.Slice && part.Key == "Review") || part.Key == "Removed");
}
#endif
