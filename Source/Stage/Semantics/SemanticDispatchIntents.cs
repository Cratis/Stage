// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Diagnostics;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Reads the internal ability dispatch intent records Stage reserves in the event log. Nothing here dispatches or writes.
/// </summary>
internal static class SemanticDispatchIntents
{
    /// <summary>The reserved stored event type id.</summary>
    internal const string EventTypeId = "cratis.stage.ability-dispatch-intent-recorded";

    /// <summary>The only generation this version reads.</summary>
    internal const uint Generation = 1;

    /// <summary>The diagnostic code of an unreadable or conflicting dispatch intent.</summary>
    internal const string Unreadable = "STAGE-ESM-096";

    /// <summary>The diagnostic code of recorded intents this version does not dispatch.</summary>
    internal const string NotDispatched = "STAGE-ESM-097";

    /// <summary>
    /// Gets whether an event type is the reserved dispatch intent type, whatever its generation.
    /// </summary>
    /// <param name="type">The stored event type.</param>
    /// <returns>True for the exact reserved id.</returns>
    internal static bool IsDispatchIntent(Cratis.Chronicle.Contracts.Sequences.EventType type) => string.Equals(type.Id, EventTypeId, StringComparison.Ordinal);

    /// <summary>
    /// Decodes a stored dispatch intent. Content problems are reported as a reason and never thrown.
    /// </summary>
    /// <param name="stored">The stored record.</param>
    /// <returns>The intent, or why the record cannot be read.</returns>
    internal static (SemanticDispatchIntent? Intent, string? Reason) Decode(AppendedEventResponse stored)
    {
        var sequence = stored.Context.SequenceNumber;
        var generation = stored.Context.EventType.Generation;
        if (generation != Generation || stored.Revisions.Any() || stored.GenerationalContent.Any(entry => entry.Key != Generation))
        {
            return (null, $"Dispatch intent record {sequence} has unsupported generation {generation} or a revision; it is never acted on.");
        }

        try
        {
            using var document = JsonDocument.Parse(stored.Content);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !Readable(root))
            {
                return Malformed(sequence, "content");
            }

            if (Text(root, "causeOccurrenceId") is not { } cause)
            {
                return Malformed(sequence, "causeOccurrenceId");
            }

            if (!root.TryGetProperty("slot", out var slot) || slot.ValueKind != JsonValueKind.Object)
            {
                return Malformed(sequence, "slot");
            }

            if (Index(slot, "fact") is not { } fact)
            {
                return Malformed(sequence, "slot.fact");
            }

            if (Index(slot, "trigger") is not { } trigger)
            {
                return Malformed(sequence, "slot.trigger");
            }

            if (Index(slot, "invocation") is not { } invocation)
            {
                return Malformed(sequence, "slot.invocation");
            }

            return Text(root, "dispatchRef") is { } dispatchRef
                ? (new SemanticDispatchIntent(sequence, cause, new(fact, trigger, invocation), dispatchRef), null)
                : Malformed(sequence, "dispatchRef");
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
        {
            // Unpaired UTF-16 surrogates in the content or in an escaped property name surface as ArgumentException or InvalidOperationException.
            return Malformed(sequence, "content");
        }
    }

    /// <summary>
    /// Reads the dispatch intents of a history without acting on any.
    /// </summary>
    /// <param name="history">The stored records.</param>
    /// <returns>The readable intents and the diagnostics of the rest.</returns>
    internal static SemanticDispatchIntentInventory Scan(IEnumerable<AppendedEventResponse> history)
    {
        var diagnostics = new List<SemanticModelLoadDiagnostic>();
        var decoded = new List<SemanticDispatchIntent>();
        foreach (var stored in history.Where(@event => IsDispatchIntent(@event.Context.EventType)).OrderBy(@event => @event.Context.SequenceNumber))
        {
            var (intent, reason) = Decode(stored);
            if (intent is null)
            {
                diagnostics.Add(Warning(reason!));
                continue;
            }

            decoded.Add(intent);
        }

        var committed = new List<SemanticDispatchIntent>();
        foreach (var group in decoded.GroupBy(intent => (intent.CauseOccurrenceId, intent.Slot)))
        {
            var members = group.ToArray();
            if (members.Select(member => member.DispatchRef).Distinct(StringComparer.Ordinal).Count() > 1)
            {
                var sequences = string.Join(", ", members.Select(member => member.SequenceNumber));
                diagnostics.Add(Warning($"Dispatch intent records {sequences} conflict for one slot; the slot is never acted on."));
                continue;
            }

            committed.Add(members[0]);
        }

        return new([.. committed.OrderBy(intent => intent.SequenceNumber)], [.. diagnostics]);
    }

    static (SemanticDispatchIntent?, string?) Malformed(ulong sequence, string field) =>
        (null, $"Dispatch intent record {sequence} has an unreadable '{field}' (generation {Generation}); it is never acted on.");

    static string? Text(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        // A string escaping a lone UTF-16 surrogate parses as JSON but cannot be read as text; the record is unreadable.
        try
        {
            return value.GetString() is { Length: > 0 } text ? text : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    static int? Index(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? Integer(value.GetRawText()) : null;

    // Reads a JSON number exactly: decimal parsing rounds tiny fractions such as 1e-29 to zero, so the digits and exponent are compared instead.
    static int? Integer(string raw)
    {
        var exponentAt = raw.IndexOfAny(['e', 'E']);
        var mantissa = exponentAt < 0 ? raw : raw[..exponentAt];
        var negative = mantissa.StartsWith('-');
        var unsigned = negative ? mantissa[1..] : mantissa;
        var point = unsigned.IndexOf('.');
        var fractionLength = point < 0 ? 0 : unsigned.Length - point - 1;
        var digits = unsigned.Replace(".", string.Empty, StringComparison.Ordinal).TrimStart('0');
        if (digits.Length == 0)
        {
            return 0;
        }

        if (!long.TryParse(exponentAt < 0 ? "0" : raw[(exponentAt + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var exponent))
        {
            return null;
        }

        var significant = digits.TrimEnd('0');
        var scale = exponent - fractionLength + (digits.Length - significant.Length);
        if (negative || scale < 0 || significant.Length + scale > 10)
        {
            return null;
        }

        var number = long.Parse(significant + new string('0', (int)scale), CultureInfo.InvariantCulture);
        return number <= int.MaxValue ? (int)number : null;
    }

    // Every property name and string must be readable text; JsonDocument decodes names lazily and only on a matching lookup.
    static bool Readable(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().All(property => property.Name is not null && Readable(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().All(Readable),
        JsonValueKind.String => element.GetString() is not null,
        _ => true
    };

    static SemanticModelLoadDiagnostic Warning(string message) => new(Unreadable, message) { Severity = DiagnosticSeverity.Warning };
}
