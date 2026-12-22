// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Contracts.Execution;

public sealed partial class ScreenplayBodyExecutionProvider
{
    /// <inheritdoc/>
    public async ValueTask<SemanticComputeBodyResult> ComputeAsync(
        SemanticImplementationBody body, SemanticComputeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Refusal(
                body,
                role => role == SemanticImplementationRole.WorkflowCompute,
                "Body changed since compile or is not a workflow compute body.") is { } refusal)
        {
            return SemanticComputeBodyResult.Unsupported(refusal);
        }
        var shape = manifest.Entries.Single(entry => entry.RequirementId == body.Requirement.RequirementId).Compute;
        if (shape is null || ComputeMembers(context, shape) is not { } members)
        {
            return SemanticComputeBodyResult.Unsupported(BodyDiagnostics.Format(
                BodyDiagnostics.WorkerFailed, "The invocation does not match the compiled compute context."));
        }
        var evaluation = await worker.ComputeAsync(new(body.Requirement.RequirementId, members), cancellationToken).ConfigureAwait(false);
        return BodyComputeWire.Read(evaluation, shape) ?? SemanticComputeBodyResult.Unsupported(
            evaluation.Diagnostic ?? BodyDiagnostics.Format(Code(evaluation.Outcome), "Body execution did not produce a compute answer."));
    }

    static ImmutableDictionary<string, JsonElement>? ComputeMembers(SemanticComputeContext context, BodyComputeShape shape)
    {
        if (context.Workflow != shape.Workflow || context.Node != shape.Node || shape.HasTrigger != (context.Trigger is not null))
        {
            return null;
        }
        var key = context.Key switch
        {
            null or SemanticNullValue => SemanticValue.Null,
            SemanticTextValue text => text,
            SemanticNumberValue number => SemanticValue.Text(number.Value.ToString(CultureInfo.InvariantCulture)),
            SemanticBooleanValue boolean => SemanticValue.Text(boolean.Value ? "true" : "false"),
            _ => null
        };
        if (key is null) return null;
        var members = new Dictionary<string, SemanticValue>(StringComparer.Ordinal)
        {
            ["Workflow"] = SemanticValue.Text(context.Workflow),
            ["Node"] = SemanticValue.Text(context.Node),
            ["Subject"] = context.Subject ?? SemanticValue.Null,
            ["Key"] = key,
            ["Tenant"] = context.Tenant is { } tenant ? SemanticValue.Text(tenant) : SemanticValue.Null,
            ["Occurred"] = context.Occurred is { } occurred
                ? SemanticValue.Text(occurred.ToString("O", CultureInfo.InvariantCulture))
                : SemanticValue.Null
        };
        if (context.Trigger is { } trigger) members.Add("Trigger", trigger);
        foreach (var input in shape.Earlier)
        {
            var fields = context.Earlier.GetValueOrDefault(input.Node);
            var matches = fields.IsDefaultOrEmpty ? [] : fields.Where(field => field.Name == input.Field).Take(2).ToArray();
            if (matches.Length > 1) return null;
            members.Add(input.Member, matches.Length == 0 ? SemanticValue.Null : matches[0].Value);
        }
        return members.ToImmutableDictionary(pair => pair.Key, pair => SemanticValueWire.Write(pair.Value), StringComparer.Ordinal);
    }
}
