// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Execution;

/// <summary>Stable, bounded diagnostics for process isolation failures.</summary>
public static partial class BodyDiagnostics
{
    /// <summary>The call exceeded its wall-time deadline.</summary>
    public const string ExceededTime = "STAGE-IMPL-007";

    /// <summary>The managed heap limit or working-set watchdog was exceeded.</summary>
    public const string ExceededMemory = "STAGE-IMPL-008";

    /// <summary>The worker failed or is unavailable.</summary>
    public const string WorkerFailed = "STAGE-IMPL-009";

    internal const string DescribedCommandHandler = "A described (prose) handler is not executed.";
    internal const string CommandHandlerUnavailableMembers = "Stage does not supply Tenant, Identity, Occurred, CausedBy, Causation or declared provide values to command handlers.";
    internal const string DeclarativeCommandProductions = "Alternatively, remove the handler and use declarative produces mappings.";
    internal const string ExpectedCommandHandler = "Expected C# handler shape in a generated Cratis app (CommandContext, result v1): the context parameter exposes only the immutable context.Command snapshot; return a single declared event instance or a tuple in produces order. " + CommandHandlerUnavailableMembers;
    internal const string DescribedCommandHandlerGuidance = DescribedCommandHandler + " " + ExpectedCommandHandler + " " + DeclarativeCommandProductions;

    const int MaxDiagnosticLength = 240;
    const int MaxLocationLength = 120;

    static readonly Dictionary<SemanticImplementationRole, string> _slices = new()
    {
        [SemanticImplementationRole.RulePredicate] = "S1",
        [SemanticImplementationRole.CommandValidation] = "S2",
        [SemanticImplementationRole.ConceptValidation] = "S2",
        [SemanticImplementationRole.ReducerTransition] = "S3",
        [SemanticImplementationRole.PolicyPredicate] = "S4",
        [SemanticImplementationRole.ReactionEffect] = "S6",
        [SemanticImplementationRole.QueryPerformer] = "S7"
    };

    // Unquoted paths can contain spaces: once a path starts, the remainder has no reliable boundary.
    [GeneratedRegex(@"(?<boundary>^|[\s'""(=\[{:])(?:[A-Za-z]:[\\/]|\\\\|/).*", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Paths { get; }

    /// <summary>Names the unexecuted body kind and its planned delivery slice.</summary>
    /// <param name="role">The body role that is not executed.</param>
    public static string NotExecuted(SemanticImplementationRole role) => role switch
    {
        SemanticImplementationRole.WorkflowCompute => "WorkflowCompute is not executed by `cratis run` yet (Stage#1325 slice S3).",
        SemanticImplementationRole.CommandHandler => $"This {role} is not executed by `cratis run`. {DescribedCommandHandlerGuidance}",
        _ => $"{role} is not executed by `cratis run` yet (Stage#891 slice {_slices.GetValueOrDefault(role, "not scheduled")})."
    };

    /// <summary>Formats one sanitized line without file paths or stack frames.</summary>
    /// <param name="code">The stable diagnostic code.</param>
    /// <param name="message">The raw message, from which paths and stack frames are removed.</param>
    public static string Format(string code, string message) => Bound($"{code}: {Sanitize(message)}");

    internal static string Format(string code, BodyCompilerDiagnostic diagnostic)
    {
        var prefix = diagnostic.Location is { } source ? $"{source.Path}:{source.Line}" : string.Empty;
        var mapped = prefix.Length is > 0 and <= MaxLocationLength ? $"{prefix}: " : string.Empty;
        var header = $"{code}: {mapped}";
        if (diagnostic.Description.Length > 0 && header.Length + diagnostic.Description.Length + 2 + diagnostic.Id.Length <= MaxDiagnosticLength)
            header += $"{diagnostic.Description}: ";
        header += diagnostic.Id;
        return header.Length + 2 >= MaxDiagnosticLength ? header : Bound($"{header}: {Sanitize(diagnostic.Message)}");
    }

    internal static (string Path, int Line)? ReadLocation(BodyUnitEntry entry, IReadOnlySet<string> documents)
    {
        if (entry is not { Admitted: false, DiagnosticCode: { } code, DiagnosticMessage: { } message }) return null;
        var start = $"{code}: ";
        if (!message.StartsWith(start, StringComparison.Ordinal)) return null;
        var rest = message.AsSpan(start.Length);
        var end = rest.IndexOf(": ", StringComparison.Ordinal);
        if (end is <= 0 or > MaxLocationLength) return null;
        var prefix = rest[..end];
        var split = prefix.IndexOf(':');
        if (split < 1 || !int.TryParse(prefix[(split + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var line) || line < 1) return null;
        var path = prefix[..split].ToString();
        return documents.Contains(path) ? (path, line) : null;
    }

    static string Bound(string line) => line.Length > MaxDiagnosticLength ? line[..MaxDiagnosticLength] : line;

    static string Sanitize(string message)
    {
        var text = Paths.Replace(message.Replace('\r', ' ').Replace('\n', ' '), "${boundary}[path]");
        var stack = text.IndexOf(" at ", StringComparison.Ordinal);
        return stack >= 0 ? text[..stack] : text;
    }
}
