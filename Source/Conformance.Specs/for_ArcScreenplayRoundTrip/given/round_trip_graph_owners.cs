// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Conformance;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;

// A model older than v60 cannot say which slice declares a graph projection, while recovered source always places it in one and so binds as v60.
// The owner and the version it needs are then the only differences left out; both models stay as they are and every other difference is reported.
internal static class round_trip_graph_owners
{
    const string Projections = "/application/graphProjections[";
    const string DeclaringSlice = "]/declaringSlice";
    static readonly string[] _versionPaths = ["/languageVersion", "/schemaVersion", "/semanticVersion"];

    public static bool Unstated(ExecutableSemanticModel expected, ExecutableSemanticModel actual) =>
        round_trip_model_profile.Covers(expected) &&
        actual.SemanticVersion == SemanticVersion.V60 &&
        !expected.Application.GraphProjections.IsDefaultOrEmpty &&
        expected.Application.GraphProjections.All(projection => projection.DeclaringSlice is null);

    public static SemanticModelComparison WithoutRebinding(SemanticModelComparison comparison) =>
        new([.. comparison.Differences.Where(difference => !IsRebinding(difference))]);

    static bool IsRebinding(SemanticDifference difference) => difference.Kind switch
    {
        SemanticDifferenceKind.Changed => _versionPaths.Contains(difference.Path, StringComparer.Ordinal),
        SemanticDifferenceKind.Unexpected => difference.Path.StartsWith(Projections, StringComparison.Ordinal) && difference.Path.EndsWith(DeclaringSlice, StringComparison.Ordinal),
        _ => false
    };
}
