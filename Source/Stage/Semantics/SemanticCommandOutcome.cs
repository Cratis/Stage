// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Arc.Commands;
using Cratis.Arc.Validation;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Rendering.Cratis.Naming;
using Cratis.Stage.Sensitivity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.Stage.Semantics;

internal static class SemanticCommandOutcome
{
    internal static CommandResult Map(SemanticExecutionResult result, CorrelationId correlationId, HttpContext? httpContext, string artifact, SemanticCommand? command = null, SemanticApplication? application = null) => result switch
    {
        SemanticAccepted accepted => Accepted(accepted, correlationId, command, application),
        SemanticRejected { Category: SemanticRejectionCategory.Unauthorized } rejected => CommandResult.Unauthorized(correlationId, rejected.Details),
        SemanticRejected { Category: SemanticRejectionCategory.Constraint } rejected => new CommandResult
        {
            ValidationResults = [ValidationResult.Error(rejected.Details, members: rejected.Members, reason: ValidationResultReason.ConstraintViolation, reasonDetail: rejected.Code)]
        },
        SemanticRejected { Category: SemanticRejectionCategory.Concurrency } rejected => Concurrency(rejected.Details),
        SemanticConflict conflict => Concurrency(conflict.Details),
        SemanticRejected rejected => new CommandResult
        {
            ValidationResults = rejected.ValidationFailures.IsEmpty
                ? [ValidationResult.Error(rejected.Details, rejected.Members)]
                : rejected.ValidationFailures.Select(failure => ValidationResult.Error(failure.Message, failure.Members)).ToArray()
        },
        SemanticUnsupported { Capability: SemanticExecutionCapability.Projection } unsupported when IsMissingInstance(unsupported.Details) => MissingInstanceRefusal(unsupported.Details, httpContext, artifact),
        SemanticUnsupported unsupported => Unsupported(unsupported, httpContext, artifact),
        _ => new CommandResult { ExceptionMessages = ["Semantic execution returned an unrecognized outcome."] }
    };

    internal static object? CommittedResponse(SemanticAccepted accepted, IDictionary<string, JsonElement> fallback, SemanticCommand command, SemanticApplication application) => accepted.Response is { } response
        ? SensitiveValues.Response(Response(response), command.Response, application)
        : SensitiveValues.Payload(fallback, command.Properties, application);

    // The reference projection refuses a read model whose required properties no creating event established: the instance was never created.
    static bool IsMissingInstance(string details)
    {
        const string prefix = "Projection '";
        const string marker = "' did not establish required read-model property '";
        return details.StartsWith(prefix, StringComparison.Ordinal) && details.Contains(marker, StringComparison.Ordinal);
    }

    static CommandResult MissingInstanceRefusal(string details, HttpContext? context, string artifact)
    {
        if (context?.RequestServices?.GetService<ILoggerFactory>() is { } loggers)
        {
            SemanticCommandOutcomeLog.MissingInstance(loggers.CreateLogger(typeof(SemanticCommandOutcome)), artifact, details);
        }

        return new CommandResult { ValidationResults = [ValidationResult.Error("The instance does not exist.")] };
    }

    static CommandResult Concurrency(string details) => new()
    {
        ValidationResults = [ValidationResult.Error(details, reason: ValidationResultReason.ConcurrencyViolation)]
    };

    static CommandResult Accepted(SemanticAccepted accepted, CorrelationId correlationId, SemanticCommand? command, SemanticApplication? application) => accepted.Response is { } response
        ? new CommandResult<object?>(correlationId, command is null || application is null ? Response(response) : SensitiveValues.Response(Response(response), command.Response, application))
        : CommandResult.Success(correlationId);

    static object? Response(SemanticExecutionResponse response) => response switch
    {
        SemanticScalarExecutionResponse scalar => SemanticJsonValues.ToObject(scalar.Value),
        SemanticRecordExecutionResponse record => record.Fields.ToDictionary(field => SensitiveValues.ResponseKey(field.Name), field => SemanticJsonValues.ToObject(field.Value)),
        _ => throw new UnsupportedSemanticValue("The command response cannot be represented as JSON.")
    };

    static CommandResult Unsupported(SemanticUnsupported unsupported, HttpContext? context, string artifact)
    {
        var capability = unsupported.Capability == SemanticExecutionCapability.Unknown ? "World" : unsupported.Capability.ToString();
        if (context is not null)
        {
            context.Items[SemanticRuntimeMarkers.Unsupported] = true;
            context.Items[SemanticRuntimeMarkers.UnsupportedMessage] = $"Unsupported({capability}) {artifact}: {unsupported.Details}";
            context.Response.Headers["Stage-Unsupported-Capability"] = capability;
            context.Response.Headers["Stage-Unsupported-Artifact"] = artifact;
        }

        return new CommandResult { ExceptionMessages = [$"Unsupported({capability}) {artifact}: {unsupported.Details}"] };
    }
}
