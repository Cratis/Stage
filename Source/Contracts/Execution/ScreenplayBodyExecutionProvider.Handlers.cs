// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Contracts.Execution;

/// <summary>Command handlers: the worker sees only the command; Screenplay validates the returned payloads.</summary>
public sealed partial class ScreenplayBodyExecutionProvider
{
    /// <inheritdoc/>
    public async ValueTask<SemanticCommandBodyResult> HandleAsync(SemanticImplementationBody body, SemanticCommandContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Refusal(body, role => role == SemanticImplementationRole.CommandHandler, "Body changed since compile or is not a command handler.") is { } refusal)
            return SemanticCommandBodyResult.Unsupported(refusal);
        var members = ImmutableDictionary<string, JsonElement>.Empty.WithComparers(StringComparer.Ordinal).Add("Command", SemanticValueWire.Write(context.Command));
        var verdict = await worker.HandleAsync(new(body.Requirement.RequirementId, members), cancellationToken).ConfigureAwait(false);
        return Handled(verdict);
    }

    static SemanticCommandBodyResult Handled(BodyEvaluation verdict)
    {
        try
        {
            return string.Equals(verdict.Outcome, "produced", StringComparison.Ordinal) && verdict.Value is { } value && SemanticValueWire.Read(value) is SemanticArrayValue payloads
                ? SemanticCommandBodyResult.Produced(payloads.Values)
                : SemanticCommandBodyResult.Unsupported(verdict.Diagnostic ?? BodyDiagnostics.Format(Code(verdict.Outcome), "Body execution did not produce command events."));
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return SemanticCommandBodyResult.Unsupported(BodyDiagnostics.Format(BodyDiagnostics.WorkerFailed, "Body execution returned malformed command events."));
        }
    }
}
