// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Conformance;
using Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip;

public class when_checking_the_loss_ledger_guards
{
    const string Fixture = "Inline.LedgerGuard";
    const string Path = "/application/modules[M]/features[F]/slices[S]/commands[Book]/properties[id]/identifier";

    static readonly SemanticLossEntry _entry = new(Fixture, SemanticLossChange.Changed, Path, RoundTripDirection.Adapter, [], "Cratis/Arc#3548", null);
    static readonly RoundTripObservation _observation = new(Fixture, new([new(Path, SemanticDifferenceKind.Changed, "true", "false")]), [], []);

    [Fact]
    void should_name_the_unledgered_path_when_an_entry_is_removed()
    {
        var ledger = arc_round_trip_ledger.Load() with { Losses = [_entry] };
        Assert.True(ledger.Reconcile([_observation], requireCompleteRun: false).IsClean);

        var changed = ledger with { Losses = ledger.Losses.Remove(_entry) };
        var verdict = changed.Reconcile([_observation], requireCompleteRun: false);

        Assert.Contains(verdict.Unledgered, finding => finding.Fixture == Fixture && finding.Path == Path);
        Assert.False(verdict.IsClean);
    }

    [Fact]
    void should_reject_a_stale_entry()
    {
        var entry = _entry with { Path = "/application/not-a-real-path" };
        var ledger = arc_round_trip_ledger.Load() with { Losses = [_entry, entry] };
        var verdict = ledger.Reconcile([_observation], requireCompleteRun: false);

        Assert.Contains(verdict.Stale, finding => finding.Path == entry.Path);
        Assert.False(verdict.IsClean);
    }

    [Fact]
    void should_reject_one_entry_more_than_the_budget()
    {
        var ledger = arc_round_trip_ledger.Load();

        // Recoveries leave headroom; exercise the real boundary rather than assuming the current ledger fills it.
        var additional = ledger.Budget.MaximumEntries - ledger.Losses.Length + 1;
        var changed = ledger with { Losses = ledger.Losses.AddRange(Enumerable.Repeat(_entry, additional)) };
        var verdict = changed.Reconcile([_observation], requireCompleteRun: false);

        Assert.NotEmpty(verdict.OverBudget);
        Assert.False(verdict.IsClean);
    }

    [Fact]
    void should_reject_an_empty_fixture_set()
    {
        var verdict = arc_round_trip_ledger.Load().Reconcile([], requireCompleteRun: true, []);

        Assert.Contains(verdict.Vacuous, finding => finding.Message == "No fixture was observed.");
        Assert.False(verdict.IsClean);
    }

    [Fact]
    void should_reject_zero_comparisons_even_with_an_observation()
    {
        var observation = _observation with { Comparison = null, RecoveryCompileDiagnostics = ["PLAY0001"] };
        var verdict = arc_round_trip_ledger.Load().Reconcile([observation], requireCompleteRun: true, [observation.Fixture]);

        Assert.Equal(1, verdict.Executed);
        Assert.Equal(0, verdict.Compared);
        Assert.Contains(verdict.Vacuous, finding => finding.Message.StartsWith("No observation was compared", StringComparison.Ordinal));
        Assert.False(verdict.IsClean);
    }
}
