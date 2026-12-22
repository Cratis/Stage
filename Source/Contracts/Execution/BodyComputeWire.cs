// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Contracts.Execution;

internal static class BodyComputeWire
{
    static readonly ImmutableArray<string> _failureOutcomes = ["refused", "faulted", "exceeded-time", "exceeded-memory"];

    internal static bool Valid(BodyEvaluation evaluation, BodyComputeShape? shape) => evaluation.Outcome == "computed"
        ? Read(evaluation, shape) is not null
        : evaluation is { Compute: null, Value: null, Messages.IsEmpty: true } && _failureOutcomes.Contains(evaluation.Outcome, StringComparer.Ordinal);

    internal static SemanticComputeBodyResult? Read(BodyEvaluation evaluation, BodyComputeShape? shape)
    {
        if (shape is null || evaluation.Outcome != "computed" ||
            evaluation is not { Value: null, Diagnostic: null, Messages.IsEmpty: true, Compute: { } reply } ||
            shape.Returns.IsDefault || shape.Outlets.IsDefaultOrEmpty || reply.Returned.IsDefault ||
            reply.Returned.Length != shape.Returns.Length || !shape.Outlets.Contains(reply.Outlet, StringComparer.Ordinal))
        {
            return null;
        }

        var values = ImmutableArray.CreateBuilder<SemanticAbilityFieldValue>(reply.Returned.Length);
        try
        {
            for (var index = 0; index < reply.Returned.Length; index++)
            {
                if (reply.Returned[index] is not { } field || field.Name != shape.Returns[index]) return null;
                values.Add(new(field.Name, SemanticValueWire.Read(field.Value)));
            }
            return SemanticComputeBodyResult.Computed(reply.Outlet, values.MoveToImmutable());
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or FormatException or OverflowException)
        {
            return null;
        }
    }
}
