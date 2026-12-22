// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Stage.Contracts.Execution;

namespace Cratis.Stage.Rendering.Cratis.Execution;

internal static class BodyComputeInvocation
{
    internal static BodyEvaluation Read(object? result, BodyUnitEntry unit)
    {
        if (result is not object?[] fields || unit.Compute is not { } shape ||
            fields.Length != shape.Returns.Length + 1 || fields[0] is not string outlet ||
            !shape.Outlets.Contains(outlet, StringComparer.Ordinal))
        {
            return Refused();
        }

        var returned = shape.Returns.Select((field, index) =>
            new BodyComputeValue(field.Name, SemanticValueWire.Write(BodyStateWriter.Write(fields[index + 1], unit))));
        var evaluation = new BodyEvaluation("computed") { Compute = new(outlet, [.. returned]) };
        return BodyComputeWire.Valid(evaluation, shape) ? evaluation : Refused();
    }

    internal static bool ShapeMatches(BodyComputeShape? left, BodyComputeShape? right) => left is null || right is null
        ? left is null && right is null
        : left.Workflow == right.Workflow && left.Node == right.Node && left.HasTrigger == right.HasTrigger &&
            Same(left.Earlier, right.Earlier) && Same(left.Outlets, right.Outlets) && Same(left.Returns, right.Returns) &&
            left.UsesLongWholeNumbers == right.UsesLongWholeNumbers &&
            SameEntries(left.Concepts, right.Concepts, (a, b) => a.Underlying == b.Underlying && Same(a.Values, b.Values)) &&
            SameEntries(left.Composites, right.Composites, (a, b) => SameEntries(a, b, (x, y) => x == y));

    static BodyEvaluation Refused() => new("faulted", Diagnostic: BodyDiagnostics.Format(BodyDiagnostics.WorkerFailed, "Workflow compute body did not return an answer."));

    static bool SameEntries<T>(ImmutableDictionary<string, T>? left, ImmutableDictionary<string, T>? right, Func<T, T, bool> same) =>
        left is not null && right is not null && left.Count == right.Count &&
        left.All(entry => entry.Value is not null && right.TryGetValue(entry.Key, out var value) && value is not null && same(entry.Value, value));

    static bool Same<T>(ImmutableArray<T> left, ImmutableArray<T> right) =>
        !left.IsDefault && !right.IsDefault && left.SequenceEqual(right);
}
