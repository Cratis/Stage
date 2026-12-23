// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Claims;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Decides which direct command specifications run identity detail reads as the reference evaluator does.</summary>
internal static class SemanticIdentityDetailSpecification
{
    const string AmbiguousClaim = "ambiguous claim";

    internal static string? Rejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticCommand command)
    {
        var reads = Reads(command).Select(detail => (Detail: detail, Source: SemanticIdentityDetailAdmission.ClaimSource(context.Application, detail))).ToArray();
        if (reads.Any(read => read.Source is null))
        {
            return "only non-role claim sources are supported.";
        }

        if (ScenarioRejection(context, specification, command) is { } scenario)
        {
            return scenario;
        }

        if (specification.GivenCaller is { Id: not null } &&
            reads.Any(read => string.Equals(read.Source!.Claim, ClaimTypes.NameIdentifier, StringComparison.OrdinalIgnoreCase)))
        {
            return "a caller identifier would also supply the name identifier claim that a detail reads.";
        }

        if (reads.Any(read => !ReadsAlike(context, read.Detail, Values(specification, read.Source!.Claim))))
        {
            return "the generated application and the reference evaluator would read a caller claim value differently.";
        }

        var taken = SemanticProductionSelection.Taken(context.Application, command, specification);
        if (!specification.ThenErrors.IsEmpty || specification.ThenDenied)
        {
            // The generated handler evaluates every condition before it reads a claim, the reference one production at a time.
            if (taken.IsEmpty && command.Produces.Any(produced => SemanticConditionArithmetic.Uses(produced.When)))
            {
                return "the generated application and the reference evaluator could report condition arithmetic and an identity detail in a different order.";
            }

            return taken.Select(produced => ReferenceFailure(context, specification, produced)).FirstOrDefault(failure => failure is not null) ==
                taken.Select(produced => GeneratedFailure(context, specification, produced)).FirstOrDefault(failure => failure is not null)
                ? null
                : "the generated application and the reference evaluator would report a different identity detail first.";
        }

        foreach (var expected in specification.ThenEvents)
        {
            var absent = taken.Where(produced => produced.EventContract == expected.EventContract)
                .Select(produced => Absent(context, specification, produced)).ToArray();
            if (absent.Any(targets => !targets.SetEquals(absent[0])) ||
                (absent.Length > 0 && expected.Values.Any(value => absent[0].Contains(value.TargetProperty))))
            {
                return "an expected event property depends on a claim the caller does not supply.";
            }

            if (taken.Any(produced => produced.EventContract == expected.EventContract && ExpectsAnotherSpelling(context, specification, produced, expected)))
            {
                return "the generated application and the reference evaluator would compare an expected identity value differently.";
            }
        }

        return null;
    }

    // What a directly run command that reads its caller cannot express, whichever part of the identity it reads.
    internal static string? ScenarioRejection(SemanticApplicationContext context, SemanticSpecification specification, SemanticCommand command)
    {
        // Selecting the productions that fire evaluates their conditions, so every value they read must be known first.
        if (ReadsUnknownValue(specification, command))
        {
            return "a condition reads a command value the specification does not supply.";
        }

        if (SemanticSpecificationAdmission.CommandTriggersReaction(context, specification))
        {
            return "a reaction has no caller, so cascades from its events are not supported.";
        }

        if (specification.ThenReturns is not null || !specification.ThenReadModels.IsEmpty || !specification.ThenAbsentReadModels.IsEmpty ||
            !specification.ThenQueries.IsEmpty || !specification.ThenInvocations.IsDefaultOrEmpty)
        {
            return "only event, error and denial expectations are supported.";
        }

        return null;
    }

    // The reference omits an absent optional detail from the fact, while the generated event record holds null.
    internal static SemanticSpecification Complete(SemanticApplicationContext context, SemanticSpecification specification)
    {
        if (specification.When is not { } action || !context.Commands.TryGetValue(action.Command, out var command) ||
            !SemanticIdentityDetailSupport.Uses(command) || specification.ThenEvents.IsEmpty)
        {
            return specification;
        }

        var taken = SemanticProductionSelection.Taken(context.Application, command, specification);
        return specification with
        {
            ThenEvents =
            [
                .. specification.ThenEvents.Select(expected =>
                    taken.FirstOrDefault(produced => produced.EventContract == expected.EventContract) is { } production
                        ? expected with
                        {
                            Values = expected.Values.AddRange(Absent(context, specification, production)
                                .Where(target => expected.Values.All(value => value.TargetProperty != target) &&
                                    context.Events[expected.EventContract].Properties.Any(property => property.Id == target && property.Type.IsOptional))
                                .Select(target => new SemanticPropertyValue(target, SemanticValue.Null)))
                        }
                        : expected)
            ]
        };
    }

    static bool ReadsUnknownValue(SemanticSpecification specification, SemanticCommand command)
    {
        var action = specification.When!;
        var supplied = action.Values.Concat(action.GeneratedValues.IsDefault ? [] : action.GeneratedValues).Select(value => value.TargetProperty).ToHashSet();
        return command.Produces.Select(produced => produced.When).OfType<SemanticCondition>()
            .Any(condition => !SemanticProductionSelection.ReadsView(condition) && SemanticProductionSelection.Properties(condition).Any(property => !supplied.Contains(property)));
    }

    // The reference resolves every claim of an event before it validates any of them, in mapping order.
    static string? ReferenceFailure(SemanticApplicationContext context, SemanticSpecification specification, SemanticProducedEvent produced)
    {
        var failures = produced.Mappings.Select(mapping => Failure(context, specification, produced, mapping)).OfType<string>().ToArray();
        return failures.Contains(AmbiguousClaim) ? AmbiguousClaim : failures.FirstOrDefault();
    }

    // The generated handler resolves and validates each constructor argument in turn, in event property order.
    static string? GeneratedFailure(SemanticApplicationContext context, SemanticSpecification specification, SemanticProducedEvent produced) =>
        context.Events[produced.EventContract].Properties
            .SelectMany(property => produced.Mappings.Where(mapping => mapping.TargetProperty == property.Id))
            .Select(mapping => Failure(context, specification, produced, mapping))
            .FirstOrDefault(failure => failure is not null);

    static string? Failure(SemanticApplicationContext context, SemanticSpecification specification, SemanticProducedEvent produced, SemanticPropertyMapping mapping)
    {
        if (mapping.Source is not SemanticIdentityDetailExpression detail) return null;
        var values = Values(specification, SemanticIdentityDetailAdmission.ClaimSource(context.Application, detail)!.Claim);
        if (values.Length > 1) return AmbiguousClaim;
        if (values is [var text]) return IsCompatible(Primitive(context, detail), text) ? null : $"incompatible {detail.Detail}";

        return context.Events[produced.EventContract].Properties.Single(property => property.Id == mapping.TargetProperty).Type.IsOptional ? null : $"absent {detail.Detail}";
    }

    static bool IsCompatible(SemanticPrimitiveType primitive, string text) => primitive switch
    {
        SemanticPrimitiveType.Boolean => bool.TryParse(text, out _),
        SemanticPrimitiveType.WholeNumber => TryNumber(text, out var number) && decimal.Truncate(number) == number,
        SemanticPrimitiveType.DecimalNumber => TryNumber(text, out _),
        SemanticPrimitiveType.Uuid => Guid.TryParseExact(text, "D", out var id) && id.ToString("D", CultureInfo.InvariantCulture) == text,
        SemanticPrimitiveType.Date => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        SemanticPrimitiveType.DateTime => DateTimeOffset.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _),
        _ => true
    };

    static bool TryNumber(string text, out decimal number) =>
        decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number);

    static IEnumerable<SemanticIdentityDetailExpression> Reads(SemanticCommand command) =>
        command.Produces.SelectMany(SemanticIdentityDetailSupport.Mappings);

    // The reference compares text, while the generated event holds a parsed value that equals its other spellings.
    static bool ExpectsAnotherSpelling(SemanticApplicationContext context, SemanticSpecification specification, SemanticProducedEvent produced, SemanticSpecificationEvent expected) =>
        produced.Mappings.Any(mapping => mapping.Source is SemanticIdentityDetailExpression detail &&
            SemanticIdentityDetailAdmission.ClaimSource(context.Application, detail) is { } source &&
            Values(specification, source.Claim) is [var claim] &&
            expected.Values.SingleOrDefault(value => value.TargetProperty == mapping.TargetProperty)?.Value is SemanticTextValue text &&
            text.Value != claim && Primitive(context, detail) switch
            {
                SemanticPrimitiveType.Uuid => Guid.TryParse(text.Value, out var expectedId) && Guid.TryParse(claim, out var id) && expectedId == id,
                SemanticPrimitiveType.DateTime => DateTimeOffset.TryParse(text.Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var expectedTime) &&
                    DateTimeOffset.TryParse(claim, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) && expectedTime == time,
                _ => false
            });

    static SemanticPrimitiveType Primitive(SemanticApplicationContext context, SemanticIdentityDetailExpression detail) =>
        detail.Type.Kind == SemanticTypeReferenceKind.Concept ? context.Concepts[detail.Type.Target].Primitive : detail.Type.Primitive;

    static HashSet<SemanticId> Absent(SemanticApplicationContext context, SemanticSpecification specification, SemanticProducedEvent produced) =>
    [
        .. produced.Mappings
            .Where(mapping => mapping.Source is SemanticIdentityDetailExpression detail &&
                SemanticIdentityDetailAdmission.ClaimSource(context.Application, detail) is { } source &&
                Values(specification, source.Claim).Length == 0)
            .Select(mapping => mapping.TargetProperty)
    ];

    static string[] Values(SemanticSpecification specification, string claim) =>
        specification.GivenCaller is { Authenticated: true } caller
            ? [.. caller.Claims.Where(candidate => StringComparer.OrdinalIgnoreCase.Equals(candidate.Type, claim))
                .Select(candidate => candidate.Value).Distinct(StringComparer.Ordinal)]
            : [];

    // The generated parsers are stricter than the reference for text form, number range and date time offset.
    static bool ReadsAlike(SemanticApplicationContext context, SemanticIdentityDetailExpression detail, string[] values)
    {
        if (values is not [var text])
        {
            return true;
        }

        if (!IsWellFormed(text))
        {
            return false;
        }

        return Primitive(context, detail) switch
        {
            SemanticPrimitiveType.WholeNumber => !decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ||
                (new SemanticTypeSystem(context).Primitive(SemanticPrimitiveType.WholeNumber) == "int"
                    ? number >= int.MinValue && number <= int.MaxValue
                    : number >= long.MinValue && number <= long.MaxValue),
            SemanticPrimitiveType.DateTime => !DateTimeOffset.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _) ||
                text.EndsWith('Z') || (text.Length == 33 && text[^6] is '+' or '-'),
            _ => true
        };
    }

    static bool IsWellFormed(string text)
    {
        try
        {
            return text.IsNormalized();
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
