// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Semantics;
using Cratis.Stage.Specifications.Commands;

namespace Cratis.Stage.Specifications.Comparison;

internal static class SemanticExpectationComparer
{
    // Mirrors SemanticSpecificationRunner.Compare/CompareFacts for the admitted fact/error subset.
    internal static IReadOnlyList<string> Compare(SemanticSpecification expected, SemanticActualRun run, SemanticRejection? rejected = null)
    {
        var plan = run.Plan;
        var rejection = rejected?.Message;
        var rejectionCode = rejected?.Code;
        var denied = rejected?.Denied ?? false;
        var failures = new List<string>();
        if (expected.ThenDenied)
        {
            if (!denied) failures.Add($"Expected Unauthorized, got {(rejection is null ? "Accepted" : "Rejected (Validation)")}.");
            return failures;
        }
        if (expected.ThenErrors.Length > 0)
        {
            if (rejection is null || denied)
            {
                failures.Add("Expected Rejected, got Accepted.");
            }
            else
            {
                if (expected.When is null && expected.WhenAppended is null && expected.ThenQueries.Length == 1 &&
                    rejected!.Category != SemanticRejectionCategory.Validation)
                {
                    failures.Add($"Expected query Validation rejection, got {rejected.Category}.");
                }
                if (expected.ThenErrors[0].Code is { } code && code != rejectionCode)
                {
                    failures.Add($"Expected rejection code '{code}', got '{rejectionCode}'.");
                }
                if (expected.ThenErrors[0].Message is { } message && message != rejection)
                {
                    failures.Add($"Expected rejection message '{message}', got '{rejection}' (string key: {rejection.StartsWith("$strings.", StringComparison.Ordinal)}).");
                }
            }

            return failures;
        }

        if (rejection is not null)
        {
            // The reference reports the rejection's details after the outcome (Screenplay 4.2xx): keep the same sentence.
            failures.Add($"Expected Accepted, got Rejected.{(string.IsNullOrEmpty(rejection) ? string.Empty : $" {rejection}")}");
            return failures;
        }

        if (expected.ThenNoEvents || expected.WhenAppended is null || expected.ThenEvents.Length > 0)
        {
            // A direct append's then-events describe only its reaction effects; commands include action facts.
            CompareFacts(expected, Following(expected, run), failures, plan!);
        }
        if (!expected.ThenInvocations.IsDefaultOrEmpty)
        {
            SemanticInvocationComparison.Compare(plan!, expected.ThenInvocations, run.Invocations, expected.ThenEventsInAnyOrder, failures);
        }

        CompareCommandDestination(expected, ActionDestinations(run), plan, failures);

        return failures;
    }

    internal static IReadOnlyList<string> CompareResponse(SemanticSpecificationResponse? expected, SemanticExecutionResponse? actual) => expected switch
    {
        null => [],
        SemanticScalarSpecificationResponse scalar => CompareScalarResponse(scalar, actual),
        SemanticRecordSpecificationResponse record when actual is SemanticRecordExecutionResponse fields => CompareResponseFields(record, fields),
        _ => ["Command response does not match the expected shape."]
    };

    internal static IReadOnlyList<string> CompareProjections(SemanticSpecification expected, IReadOnlyList<SemanticRunProjections.Projected> projected, SemanticExecutionPlan plan)
    {
        var failures = new List<string>();
        foreach (var state in expected.ThenReadModels)
        {
            if (!MatchesState(state, projected, plan))
            {
                failures.Add($"Expected read model '{state.ReadModel}' with key '{state.Key}' was not found with matching values.");
            }
        }
        foreach (var absent in expected.ThenAbsentReadModels)
        {
            if (projected.Any(row => row.ReadModel == absent.ReadModel && AreEqual(row.Key, absent.Key)))
            {
                failures.Add($"Expected read model '{absent.ReadModel}' with key '{absent.Key}' to be absent.");
            }
        }
        for (var index = 0; index < expected.ThenQueries.Length; index++)
        {
            var query = expected.ThenQueries[index];
            var rows = SemanticRunQueries.Select(plan, query, projected, expected);
            if (rows.Length != query.Results.Length || query.Results.Any(result => !MatchesState(result, rows, plan, query.Exactly)))
            {
                failures.Add($"Query result at index {index} expected {query.Results.Length} row(s) with matching values, got {rows.Length}.");
            }
        }
        return failures;
    }

    // Match Screenplay v4.24.0 SemanticValueRules.AreEqual, including numeric scale and nested values.
    internal static bool AreEqual(SemanticValue left, SemanticValue right) => (left, right) switch
    {
        (SemanticNullValue, SemanticNullValue) => true,
        (SemanticTextValue a, SemanticTextValue b) => string.Equals(a.Value, b.Value, StringComparison.Ordinal),
        (SemanticNumberValue a, SemanticNumberValue b) => a.Value == b.Value,
        (SemanticBooleanValue a, SemanticBooleanValue b) => a.Value == b.Value,
        (SemanticArrayValue a, SemanticArrayValue b) => a.Values.Length == b.Values.Length && a.Values.Zip(b.Values).All(pair => AreEqual(pair.First, pair.Second)),
        (SemanticCompositeValue a, SemanticCompositeValue b) => a.Properties.Length == b.Properties.Length &&
            a.Properties.All(property => b.Properties.Any(candidate => candidate.TargetProperty == property.TargetProperty && AreEqual(property.Value, candidate.Value))),
        _ => false
    };

    static IReadOnlyList<string> CompareScalarResponse(SemanticScalarSpecificationResponse expected, SemanticExecutionResponse? actual) =>
        actual is SemanticScalarExecutionResponse response && AreEqual(expected.Value, response.Value) ? [] : ["Command response does not match the expected value."];

    static IReadOnlyList<string> CompareResponseFields(SemanticRecordSpecificationResponse expected, SemanticRecordExecutionResponse actual) =>
        [.. expected.Fields.Where(field => !actual.Fields.Any(value => value.Name == field.Name && AreEqual(value.Value, field.Value)))
            .Select(field => $"Response field '{field.Name}' does not match the expected value.")];

    static (SemanticSpecificationEvent Fact, ImmutableArray<string> Tags)[] Following(SemanticSpecification expected, SemanticActualRun run)
    {
        var skipped = expected.WhenAppended is not null && run.Plan!.Model.SemanticVersion.IsAtLeast(SemanticVersion.V6) ? run.ActionFacts ?? 1 : 0;
        return [.. Enumerable.Range(0, run.Facts.Count).Skip(skipped).Select(index => (run.Facts[index], run.FactTags[index]))];
    }

    static IReadOnlyList<SemanticValue> ActionDestinations(SemanticActualRun run) =>
        run.ActionFacts is { } count ? [.. run.Destinations.Take(count)] : run.Destinations;

    static void CompareCommandDestination(SemanticSpecification expected, IReadOnlyList<SemanticValue> destinations, SemanticExecutionPlan? plan, List<string> failures)
    {
        if (expected.When is not { } action) return;
        if (plan!.Commands[action.Command].Properties.Any(property => property.IsGenerated && property.IsIdentifier)) return;
        if (action.EventSource is { } source && destinations.Any(destination => !AreEqual(destination, source.Value)))
        {
            failures.Add("Produced fact destination does not match the specification command event source.");
        }
    }

    static void CompareFacts(SemanticSpecification expected, (SemanticSpecificationEvent Fact, ImmutableArray<string> Tags)[] actual, List<string> failures, SemanticExecutionPlan plan)
    {
        if (expected.ThenEvents.Length != actual.Length)
        {
            failures.Add($"Expected {expected.ThenEvents.Length} fact(s), got {actual.Length}.");
            return;
        }

        bool Matches(SemanticSpecificationEvent assertion, (SemanticSpecificationEvent Fact, ImmutableArray<string> Tags) actualFact) =>
            (assertion.ExpectedTags is not { IsDefault: false } tags || tags.SequenceEqual(actualFact.Tags, StringComparer.Ordinal)) &&
            MatchesRoute(assertion, actualFact.Fact, plan);

        string Mismatch(int index) => expected.ThenEvents[index].ExpectedTags is { IsDefault: false }
            ? $"Fact at index {index} does not match the expected event contract, values and exact tags."
            : $"Fact at index {index} does not match the expected event contract and values.";

        if (expected.ThenEventsInAnyOrder && plan.Model.SemanticVersion.IsAtLeast(SemanticVersion.V8))
        {
            // Match Screenplay v4.114.0: augmenting paths reassign earlier wildcard matches.
            var assignments = Enumerable.Repeat(-1, actual.Length).ToArray();
            for (var index = 0; index < expected.ThenEvents.Length; index++)
            {
                if (!Assign(index, new bool[actual.Length]))
                {
                    failures.Add(Mismatch(index));
                }
            }

            bool Assign(int expectation, bool[] visited)
            {
                for (var fact = 0; fact < actual.Length; fact++)
                {
                    if (visited[fact] || !Matches(expected.ThenEvents[expectation], actual[fact])) continue;
                    visited[fact] = true;
                    if (assignments[fact] < 0 || Assign(assignments[fact], visited))
                    {
                        assignments[fact] = expectation;
                        return true;
                    }
                }

                return false;
            }
        }
        else
        {
            // Keep the pre-v8 greedy matcher unchanged.
            var remaining = actual.ToList();
            for (var index = 0; index < expected.ThenEvents.Length; index++)
            {
                var assertion = expected.ThenEvents[index];
                var match = expected.ThenEventsInAnyOrder ? remaining.FindIndex(candidate => Matches(assertion, candidate)) : index;
                if (match < 0 || !Matches(assertion, expected.ThenEventsInAnyOrder ? remaining[match] : actual[index]))
                {
                    failures.Add(Mismatch(index));
                }

                if (expected.ThenEventsInAnyOrder && match >= 0) remaining.RemoveAt(match);
            }
        }
    }

    static bool MatchesRoute(SemanticSpecificationEvent expected, SemanticSpecificationEvent actual, SemanticExecutionPlan plan) =>
        expected.EventContract == actual.EventContract && expected.Values.Length == actual.Values.Length &&
        expected.Values.All(value => actual.Values.Any(candidate => candidate.TargetProperty == value.TargetProperty &&
            AreEqual(candidate.Value, value.Value, plan.Events[expected.EventContract].Properties.Single(property => property.Id == value.TargetProperty).Type, plan))) &&
        (expected.Route is null || SemanticRunRoutes.Format(plan, expected.Route) == SemanticRunRoutes.Format(plan, actual.Route)) &&
        (!expected.Unrouted || actual.Route is null) &&
        (expected.EventSource is null || (actual.EventSource is not null && expected.EventSource.Type == actual.EventSource.Type && AreEqual(expected.EventSource.Value, actual.EventSource.Value)));

    // Query tone words and tone are result fields without a read-model property, so they compare as plain values.
    static bool MatchesState(SemanticSpecificationReadModel state, IReadOnlyList<SemanticRunProjections.Projected> rows, SemanticExecutionPlan plan, bool exactly = false) =>
        rows.Any(row => row.ReadModel == state.ReadModel && AreEqual(row.Key, state.Key) &&
            (!(state.Exactly || exactly) || state.Values.Length == row.Values.Length) &&
            state.Values.All(expected => row.Values.Any(actual => actual.TargetProperty == expected.TargetProperty &&
                plan.ReadModels[row.ReadModel].Properties.SingleOrDefault(property => property.Id == actual.TargetProperty) is { } declared
                    ? AreEqual(actual.Value, expected.Value, declared.Type, plan)
                    : AreEqual(actual.Value, expected.Value))));

    static bool AreEqual(SemanticValue actual, SemanticValue expected, SemanticTypeReference type, SemanticExecutionPlan plan) =>
        AreEqual(
            SemanticDateTimeCanonicalization.Normalize(actual, type, plan.Model.Application),
            SemanticDateTimeCanonicalization.Normalize(expected, type, plan.Model.Application));
}
