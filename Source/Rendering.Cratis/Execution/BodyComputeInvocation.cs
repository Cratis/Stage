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
            return new("faulted", Diagnostic: BodyDiagnostics.Format(BodyDiagnostics.WorkerFailed, "Workflow compute body did not return an answer."));
        }

        var returned = shape.Returns.Select((name, index) =>
            new BodyComputeValue(name, SemanticValueWire.Write(BodyStateWriter.Write(fields[index + 1], unit))));
        return new("computed") { Compute = new(outlet, [.. returned]) };
    }

    internal static bool ShapeMatches(BodyComputeShape? left, BodyComputeShape? right) => left is null || right is null
        ? left is null && right is null
        : left.Workflow == right.Workflow && left.Node == right.Node && left.HasTrigger == right.HasTrigger &&
            Same(left.Earlier, right.Earlier) && Same(left.Outlets, right.Outlets) && Same(left.Returns, right.Returns);

    static bool Same<T>(ImmutableArray<T> left, ImmutableArray<T> right) =>
        !left.IsDefault && !right.IsDefault && left.SequenceEqual(right);
}
