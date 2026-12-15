// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Removes the unknown members that an authored query tone contributes. The renderer admits them and refuses an
/// unrenderable tone itself; A member is admitted only at the exact path it occupies under a query that declares tones.
/// </summary>
internal static partial class SemanticQueryToneAdmission
{
    static readonly string[] _toneMembers =
    [
        "SemanticKeyedQuery.Tones",
        "SemanticQueryTone.Cases",
        "SemanticQueryTone.Field",
        "SemanticQueryTone.Otherwise",
        "SemanticQueryTone.ToneField",
        "SemanticQueryToneCase.Condition",
        "SemanticQueryToneCase.Outcome",
        "SemanticQueryToneOutcome.Label",
        "SemanticQueryToneOutcome.Tone",
        "SemanticConditionOperand.Clock",
        "SemanticClockOperand.Amount",
        "SemanticClockOperand.Kind",
        "SemanticClockOperand.Unit",
        "SemanticClockKind.Now",
        "SemanticClockUnit.Hour",
        "SemanticClockUnit.Minute"
    ];

    [GeneratedRegex(@"^Application\.Modules\[(?<module>0|[1-9]\d*)\]\.Features\[(?<feature>0|[1-9]\d*)\](?:\.Features\[(?<feature>0|[1-9]\d*)\])*\.Slices\[(?<slice>0|[1-9]\d*)\]\.Queries\[(?<query>0|[1-9]\d*)\]\.Tones(?<tail>.*)$", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex TonePath { get; }

    [GeneratedRegex(@"^Application\.Modules\[(?<module>0|[1-9]\d*)\]\.Features\[(?<feature>0|[1-9]\d*)\](?:\.Features\[(?<feature>0|[1-9]\d*)\])*\.Slices\[(?<slice>0|[1-9]\d*)\]\.Queries\[(?<query>0|[1-9]\d*)\]\.Where(?<tail>(?:\.(?:Left|Right))*\.Right\.Clock(?<amount>\.Amount)?(?<leaf>\.(?:Kind|Unit))?)$", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex WherePath { get; }

    [GeneratedRegex(@"^Application\.Modules\[(?<module>0|[1-9]\d*)\]\.Features\[(?<feature>0|[1-9]\d*)\](?:\.Features\[(?<feature>0|[1-9]\d*)\])*\.Slices\[(?<slice>0|[1-9]\d*)\]\.Queries\[(?<query>0|[1-9]\d*)\]\.Calendar\.(?<leaf>TimeZone|ContextMember)$", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex CalendarPath { get; }

    [GeneratedRegex(@"^(?:\.Cases\[(?<case>0|[1-9]\d*)\]\.Outcome|\.Otherwise)\.(?<leaf>Label|Tone)$", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex OutcomeTail { get; }

    [GeneratedRegex(@"^\.Cases\[(?<case>0|[1-9]\d*)\]", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex CaseIndex { get; }

    [GeneratedRegex(@"^\.Cases\[(?<case>0|[1-9]\d*)\]\.(?<leaf>Condition|Outcome)$", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex CaseLeaf { get; }

    [GeneratedRegex(@"^\.Cases\[(?<case>0|[1-9]\d*)\]\.Condition(?:\.(?:Left|Right))*\.Right\.Clock(?<amount>\.Amount)?$", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex ClockLeaf { get; }

    internal static EsmSupportStanding Known(EsmSupportStanding standing, ExecutableSemanticModel model) =>
        standing with { UnknownMembers = [.. standing.UnknownMembers.Where(member => !Admits(model.Application, member))] };

    static bool Admits(SemanticApplication application, SemanticUnknownMember member)
    {
        if (string.IsNullOrEmpty(member.Path)) return false;
        if (string.Equals(member.Member, "SemanticCommandCalendar.TimeZone", StringComparison.Ordinal) ||
            string.Equals(member.Member, "SemanticCommandCalendar.ContextMember", StringComparison.Ordinal))
        {
            var calendar = CalendarPath.Match(member.Path);
            return calendar.Success && QueryOf(application, calendar)?.Calendar is not null &&
                member.Member == $"SemanticCommandCalendar.{calendar.Groups["leaf"].Value}";
        }
        if (!_toneMembers.Contains(member.Member, StringComparer.Ordinal)) return false;
        if (WherePath.Match(member.Path) is { Success: true } where)
        {
            // A fixed row filter's clock operand sits at the same shape as a tone case's, under the query's own Where.
            return QueryOf(application, where) is { Where: not null } && member.Member switch
            {
                "SemanticConditionOperand.Clock" => !where.Groups["amount"].Success && !where.Groups["leaf"].Success,
                "SemanticClockOperand.Amount" => where.Groups["amount"].Success,
                "SemanticClockOperand.Kind" or "SemanticClockKind.Now" => where.Groups["leaf"].Value == ".Kind",
                _ => where.Groups["leaf"].Value == ".Unit"
            };
        }

        var match = TonePath.Match(member.Path);
        if (!match.Success || QueryOf(application, match) is not { Tones: { } tone }) return false;

        var tail = match.Groups["tail"].Value;
        var expected = member.Member switch
        {
            "SemanticKeyedQuery.Tones" => string.Empty,
            "SemanticQueryTone.Cases" => ".Cases",
            "SemanticQueryTone.Field" => ".Field",
            "SemanticQueryTone.Otherwise" => ".Otherwise",
            "SemanticQueryTone.ToneField" => ".ToneField",
            _ => null
        };
        if (expected is not null) return tail == expected;

        var outcome = OutcomeTail.Match(tail);
        return member.Member switch
        {
            "SemanticQueryToneCase.Condition" or "SemanticQueryToneCase.Outcome" =>
                CaseLeaf.Match(tail) is { Success: true } leaf && leaf.Groups["leaf"].Value == member.Member["SemanticQueryToneCase.".Length..] && CaseExists(tone, tail),
            "SemanticQueryToneOutcome.Label" or "SemanticQueryToneOutcome.Tone" =>
                outcome.Success && outcome.Groups["leaf"].Value == member.Member["SemanticQueryToneOutcome.".Length..] && OutcomeExists(tone, outcome),
            "SemanticConditionOperand.Clock" => ClockLeaf.Match(tail) is { Success: true } clock && !clock.Groups["amount"].Success && CaseExists(tone, tail),
            _ => ClockLeaf.Match(tail) is { Success: true } clock && clock.Groups["amount"].Success && CaseExists(tone, tail)
        };
    }

    static SemanticKeyedQuery? QueryOf(SemanticApplication application, Match match)
    {
        var modules = application.Modules;
        if (!Index(match, "module", modules.Length)) return null;
        var features = modules[Value(match, "module")].Features;
        SemanticFeature? feature = null;
        foreach (var capture in match.Groups["feature"].Captures.Select(capture => int.Parse(capture.Value, CultureInfo.InvariantCulture)))
        {
            if (capture >= features.Length) return null;
            feature = features[capture];
            features = feature.Features;
        }

        if (feature is null) return null;
        var slice = Value(match, "slice");
        if (slice >= feature.Slices.Length) return null;
        var queries = feature.Slices[slice].Queries;
        var query = Value(match, "query");
        return query < queries.Length ? queries[query] : null;
    }

    static bool Index(Match match, string group, int length) => Value(match, group) < length;

    static int Value(Match match, string group) => int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    static bool CaseExists(SemanticQueryTone tone, string tail) =>
        int.Parse(CaseIndex.Match(tail).Groups["case"].Value, CultureInfo.InvariantCulture) < tone.Cases.Length;

    static bool OutcomeExists(SemanticQueryTone tone, Match outcome) => outcome.Groups["case"].Success
        ? int.Parse(outcome.Groups["case"].Value, CultureInfo.InvariantCulture) < tone.Cases.Length
        : tone.Otherwise is not null;
}
