// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;

namespace Cratis.Stage.Semantics;

internal static partial class SemanticFactAppenderLogging
{
    [LoggerMessage(LogLevel.Warning, "Publishing without crash recovery because a public event contract contains personal or secret fields.")]
    internal static partial void PublicationContainsProtectedFields(this ILogger logger);

    [LoggerMessage(LogLevel.Warning, "Continuing without crash recovery because Chronicle did not advertise effect receipt support.")]
    internal static partial void EffectReceiptsNotAdvertised(this ILogger logger);

    [LoggerMessage(LogLevel.Warning, "Retrying an outbox append after Chronicle could not settle its effect receipt (attempt {Attempt}).")]
    internal static partial void RetryingUnsettledPublication(this ILogger logger, int attempt);

    [LoggerMessage(LogLevel.Warning, "Chronicle refused an event-log append with {ErrorCount} error(s).")]
    internal static partial void EventLogAppendRefused(this ILogger logger, int errorCount);
}
