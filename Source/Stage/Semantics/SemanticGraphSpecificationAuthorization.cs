// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Semantics;

/// <summary>Checks the graph query's authorization before asserting its rows.</summary>
/// <param name="application">The application containing the queries and their policies.</param>
/// <param name="specification">The graph specification supplying the caller and expected decision.</param>
/// <param name="languageVersion">The language version of the application.</param>
/// <param name="semanticVersion">The semantic version of the application.</param>
internal sealed class SemanticGraphSpecificationAuthorization(SemanticApplication application, SemanticGraphSpecification specification, LanguageVersion languageVersion, SemanticVersion semanticVersion)
{
    readonly Lazy<SemanticExecutionPlan?> _plan = new(() => SemanticExecutionPlan.CompileForSpecifications(
        ExecutableSemanticModel.Create(languageVersion, semanticVersion, application)).Plan);

    internal bool ShouldAssert(SemanticGraphQueryExpectation expectation, ImmutableArray<string>.Builder failures)
    {
        var query = application.GraphQueries.FirstOrDefault(candidate => candidate.Name == expectation.Query);
        if (query is null) return true; // Let the row assertion report the missing declaration.

        if (specification.GivenCaller is null && !specification.ThenDenied && !SemanticCallerUserName.Uses(query.Authorization, application)) return true;

        var refusal = Refusal(query, expectation);
        if (refusal is not null and not SemanticRecordedStatePolicies.DeniedReason)
        {
            failures.Add($"{NotEvaluated(query)}{refusal}");
        }
        else if (specification.ThenDenied && refusal is null)
        {
            failures.Add(AllowedDespiteDenial(query));
        }
        else if (!specification.ThenDenied && refusal is not null)
        {
            failures.Add($"Expected graph query '{query.Name}' to be accepted, but the caller is not authorized.");
        }

        return !specification.ThenDenied && refusal is null;
    }

    static string NotEvaluated(SemanticGraphQuery query) => $"Graph query '{query.Name}' authorization was not evaluated. ";

    static string AllowedDespiteDenial(SemanticGraphQuery query) => $"Expected graph query '{query.Name}' to be denied, but the caller is authorized.";

    ExecutableSemanticModel? Reference(SemanticApplication application)
    {
        try
        {
            return ExecutableSemanticModel.Create(languageVersion, semanticVersion, application);
        }
        catch (InvalidSemanticContract)
        {
            return null;
        }
    }

    string? Refusal(SemanticGraphQuery query, SemanticGraphQueryExpectation expectation)
    {
        if (query.Authorization is null) return null;
        if (SemanticRecordedStatePolicies.AreUsedBy(query.Authorization, application)) return RefusalFromGivenEvents(query, expectation);
        if (_plan.Value is not { } plan) return "The application has no execution plan.";

        // Default claims and roles represent an absent caller, not a supplied unauthenticated caller.
        var caller = specification.GivenCaller ?? new SemanticCaller(false, default, default);
        var arguments = expectation.Arguments.ToDictionary(argument => argument.Property, argument => argument.Value, StringComparer.Ordinal);
        return SemanticGraphQueryAuthorization.Refusal(query, plan, caller, arguments);
    }

    // The reference runner projects the given and appended events into the state a policy reads. Expecting a denial makes it report the
    // decision alone, without comparing rows. Only its exact words for an allowed caller let the caller in.
    string? RefusalFromGivenEvents(SemanticGraphQuery query, SemanticGraphQueryExpectation expectation)
    {
        var decision = specification with { GivenGraphs = [], ThenGraphs = [], ThenDenied = true, ThenQueries = [expectation] };
        if (Reference(application with { GraphSpecifications = [decision] }) is not { } model) return "The application cannot be verified with this specification alone.";
        if (SemanticGraphRunner.RunAll(model) is not [{ Failures: var failures }]) return "The decision was not reported.";
        if (failures.IsEmpty) return SemanticRecordedStatePolicies.DeniedReason;
        if (failures is [var allowed] && allowed == AllowedDespiteDenial(query)) return null;

        return failures.FirstOrDefault(failure => failure.StartsWith(NotEvaluated(query), StringComparison.Ordinal)) is { } unevaluated
            ? unevaluated[NotEvaluated(query).Length..]
            : "The decision was not recognized.";
    }
}
