// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Names the compliance marking of a value in an origin contract. Free-text reasons are never part of it.
/// </summary>
internal static class OriginContractCompliance
{
    const string Personal = "personal";
    const string Criminal = "criminal";
    const string Special = "special:";
    const string Secret = "secret:";

    static readonly HashSet<string> _names =
    [
        Personal, Criminal,
        $"{Special}racialOrEthnicOrigin", $"{Special}politicalOpinions", $"{Special}religiousOrPhilosophicalBeliefs", $"{Special}tradeUnionMembership",
        $"{Special}genetic", $"{Special}biometric", $"{Special}health", $"{Special}sexLifeOrSexualOrientation",
        $"{Secret}subject", $"{Secret}namespace", $"{Secret}global"
    ];

    /// <summary>Lists the markings of a modeled value.</summary>
    /// <param name="compliance">The modeled classification, or null when the value is not marked.</param>
    /// <returns>The markings, empty when the value is not marked.</returns>
    internal static ImmutableArray<string> Of(SemanticConceptCompliance? compliance)
    {
        var markings = ImmutableArray.CreateBuilder<string>();
        if (compliance?.Personal is { } personal)
        {
            markings.Add(Personal);
            if (personal.Special is { } category) markings.Add($"{Special}{category}");
            if (personal.Criminal) markings.Add(Criminal);
        }

        // A secret without a declared scope is encrypted for the subject.
        if (compliance?.Secret is { } secret) markings.Add($"{Secret}{secret.Scope ?? "subject"}");
        return markings.ToImmutable();
    }

    /// <summary>Checks that the property states only known markings when required, and omits the field otherwise.</summary>
    /// <param name="property">The origin property.</param>
    /// <param name="requiresMarkings">Whether the manifest version requires an explicit array.</param>
    /// <returns>Whether the markings conform to the manifest version.</returns>
    internal static bool IsValid(OriginContractProperty property, bool requiresMarkings) => requiresMarkings
        ? !property.Compliance.IsDefault && IsValid(property.Compliance)
        : !property.HasCompliance;

    static bool IsValid(ImmutableArray<string> markings)
    {
        if (markings.IsEmpty) return true;
        if (markings.Length > _names.Count) return false;
        var stated = new HashSet<string>(StringComparer.Ordinal);
        return markings.All(marking => marking is not null && _names.Contains(marking) && stated.Add(marking));
    }
}
