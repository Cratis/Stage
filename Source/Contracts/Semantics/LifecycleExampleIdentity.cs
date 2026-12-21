// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Syntax;

namespace Cratis.Stage.Contracts.Semantics;

/// <summary>Identifies a lifecycle example by its declaration, not by a generated C# identifier.</summary>
/// <param name="IsWorkflow">Whether the owner is a workflow rather than a state machine.</param>
/// <param name="Owner">The authored owner name.</param>
/// <param name="Example">The authored example name.</param>
/// <param name="Ordinal">The one-based occurrence of this name within its owner.</param>
/// <param name="ExpectationOrdinal">The one-based expectation, or zero for the example itself.</param>
public sealed record LifecycleExampleIdentity(bool IsWorkflow, string Owner, string Example, int Ordinal, int ExpectationOrdinal = 0)
{
    internal static ImmutableDictionary<LifecycleExampleIdentity, SourceLocation> Origins(ApplicationSyntax? syntax)
    {
        if (syntax is null) return [];

        return syntax.StateMachines.SelectMany(owner => Locations(false, owner.Name, owner.Specifications))
            .Concat(syntax.Workflows.SelectMany(owner => Locations(true, owner.Name, owner.Specifications)))
            .ToImmutableDictionary();
    }

    static IEnumerable<KeyValuePair<LifecycleExampleIdentity, SourceLocation>> Locations(bool isWorkflow, string owner, IEnumerable<LifecycleSpecificationSyntax> examples) =>
        examples.GroupBy(example => example.Name, StringComparer.Ordinal)
            .SelectMany(group => group.SelectMany((example, index) => LocationsForExample(new(isWorkflow, owner, example.Name, index + 1), example)));

    static IEnumerable<KeyValuePair<LifecycleExampleIdentity, SourceLocation>> LocationsForExample(LifecycleExampleIdentity identity, LifecycleSpecificationSyntax example)
    {
        yield return KeyValuePair.Create(identity, example.Location);
        var ordinal = 0;
        foreach (var expectation in example.Then)
        {
            yield return KeyValuePair.Create(identity with { ExpectationOrdinal = ++ordinal }, expectation.Location);
        }
    }
}
