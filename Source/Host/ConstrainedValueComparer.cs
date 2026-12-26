// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Host;

// Compares constrained values and event sources the way the reference's constraint check does, which is internal.
// Casing is only ignored for the constrained values themselves, never inside a list or a composite value.
internal sealed class ConstrainedValueComparer(bool ignoreCasing) : IEqualityComparer<SemanticValue>, IEqualityComparer<ImmutableArray<SemanticValue>>
{
    public bool Equals(SemanticValue? x, SemanticValue? y) => ignoreCasing && x is SemanticTextValue first && y is SemanticTextValue second
        ? string.Equals(first.Value.ToLowerInvariant(), second.Value.ToLowerInvariant(), StringComparison.Ordinal)
        : Same(x, y);

    public int GetHashCode(SemanticValue obj) => ignoreCasing && obj is SemanticTextValue text
        ? text.Value.ToLowerInvariant().GetHashCode(StringComparison.Ordinal)
        : HashOf(obj);

    public bool Equals(ImmutableArray<SemanticValue> x, ImmutableArray<SemanticValue> y) =>
        x.Length == y.Length && x.Zip(y).All(pair => Equals(pair.First, pair.Second));

    public int GetHashCode(ImmutableArray<SemanticValue> obj) => obj.Aggregate(0, (hash, value) => HashCode.Combine(hash, GetHashCode(value)));

    static bool Same(SemanticValue? left, SemanticValue? right) => (left, right) switch
    {
        (SemanticNullValue, SemanticNullValue) => true,
        (SemanticTextValue a, SemanticTextValue b) => a.Value == b.Value,
        (SemanticNumberValue a, SemanticNumberValue b) => a.Value == b.Value,
        (SemanticBooleanValue a, SemanticBooleanValue b) => a.Value == b.Value,
        (SemanticArrayValue a, SemanticArrayValue b) => a.Values.Length == b.Values.Length && a.Values.Zip(b.Values).All(pair => Same(pair.First, pair.Second)),
        (SemanticCompositeValue a, SemanticCompositeValue b) => a.Properties.Length == b.Properties.Length && a.Properties.All(property => b.Properties.Any(other => other.TargetProperty == property.TargetProperty && Same(other.Value, property.Value))),
        _ => false
    };

    // The properties of a composite value have no fixed order, so their hashes are added up.
    static int HashOf(SemanticValue value) => value switch
    {
        SemanticTextValue text => text.Value.GetHashCode(StringComparison.Ordinal),
        SemanticNumberValue number => number.Value.GetHashCode(),
        SemanticBooleanValue boolean => boolean.Value.GetHashCode(),
        SemanticArrayValue array => array.Values.Aggregate(0, (hash, item) => HashCode.Combine(hash, HashOf(item))),
        SemanticCompositeValue composite => composite.Properties.Aggregate(0, (hash, property) => unchecked(hash + HashCode.Combine(property.TargetProperty, HashOf(property.Value)))),
        _ => 0
    };
}
