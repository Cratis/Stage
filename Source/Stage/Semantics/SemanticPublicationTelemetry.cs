// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.Metrics;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Metrics for publication durability. Tags carry the stored event type only, never field values.
/// </summary>
internal static class SemanticPublicationTelemetry
{
    /// <summary>The meter name.</summary>
    public const string MeterName = "Cratis.Stage.Publication";

    /// <summary>The counter of public events published without a durable intent because they carry personal or secret fields.</summary>
    public const string UnrecoverablePublicationsName = "stage.publication.unrecoverable";

    /// <summary>The tag naming the stored event type.</summary>
    public const string EventTypeTag = "event_type";

    static readonly Meter _meter = new(MeterName);
    static readonly Counter<long> _unrecoverable = _meter.CreateCounter<long>(
        UnrecoverablePublicationsName,
        description: "Batches published without crash recovery because a public event contains personal or secret fields.");

    internal static void UnrecoverablePublication(string[] eventTypes)
    {
        foreach (var eventType in eventTypes)
        {
            _unrecoverable.Add(1, new KeyValuePair<string, object?>(EventTypeTag, eventType));
        }
    }
}
