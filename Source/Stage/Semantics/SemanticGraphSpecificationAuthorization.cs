// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

/// <summary>Checks the graph query's authorization before asserting its rows.</summary>
/// <param name="application">The application containing the queries and their policies.</param>
/// <param name="specification">The graph specification supplying the caller and expected decision.</param>
internal sealed class SemanticGraphSpecificationAuthorization(SemanticApplication application, SemanticGraphSpecification specification)
{
    readonly Lazy<SemanticExecutionPlan?> _plan = new(() => SemanticExecutionPlan.CompileForSpecifications(
        ExecutableSemanticModel.Create(LanguageVersion.V83, SemanticVersion.V83, application)).Plan);

    internal bool ShouldAssert(SemanticGraphQueryExpectation expectation, ImmutableArray<string>.Builder failures)
    {
        if (specification.GivenCaller is null && !specification.ThenDenied) return true;

        var query = application.GraphQueries.FirstOrDefault(candidate => candidate.Name == expectation.Query);
        if (query is null) return true; // Let the row assertion report the missing declaration.

        var refusal = Refusal(query, expectation);
        if (refusal is not null and not "Caller is not authorized.")
        {
            failures.Add($"Graph query '{query.Name}' authorization was not evaluated. {refusal}");
        }
        else if (specification.ThenDenied && refusal is null)
        {
            failures.Add($"Expected graph query '{query.Name}' to be denied, but the caller is authorized.");
        }
        else if (!specification.ThenDenied && refusal is not null)
        {
            failures.Add($"Expected graph query '{query.Name}' to be accepted, but the caller is not authorized.");
        }

        return !specification.ThenDenied && refusal is null;
    }

    string? Refusal(SemanticGraphQuery query, SemanticGraphQueryExpectation expectation)
    {
        if (query.Authorization is null) return null;
        if (_plan.Value is not { } plan) return "The application has no execution plan.";

        // Default claims and roles represent an absent caller, not a supplied unauthenticated caller.
        var caller = specification.GivenCaller ?? new SemanticCaller(false, default, default);
        var arguments = expectation.Arguments.ToDictionary(argument => argument.Property, argument => argument.Value, StringComparer.Ordinal);
        return SemanticGraphQueryAuthorization.Refusal(query, plan, caller, arguments);
    }
}
