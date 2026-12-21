// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// Removes only recognized clock members whose exact path and owner identify an audited calendar or command rule.
/// </summary>
internal static class SemanticCommandClockAdmission
{
    static readonly Dictionary<string, string> _clockPaths = new(StringComparer.Ordinal)
    {
        ["SemanticClockExpression.Operand"] = string.Empty,
        ["SemanticClockExpression.Type"] = string.Empty,
        ["SemanticExpressionKind.Clock"] = string.Empty,
        ["SemanticClockOperand.Amount"] = "Amount",
        ["SemanticClockOperand.AmountFrom"] = "AmountFrom",
        ["SemanticClockAmountReference.Property"] = "AmountFrom.Property",
        ["SemanticClockAmountReference.Read"] = "AmountFrom.Read",
        ["SemanticClockOperand.DateOf"] = "DateOf",
        ["SemanticClockOperand.Kind"] = "Kind",
        ["SemanticClockOperand.Unit"] = "Unit",
        ["SemanticClockKind.Now"] = "Kind",
        ["SemanticClockKind.Today"] = "Kind",
        ["SemanticClockUnit.Day"] = "Unit",
        ["SemanticClockUnit.Hour"] = "Unit",
        ["SemanticClockUnit.Minute"] = "Unit",
        ["SemanticConditionOperand.Clock"] = string.Empty,
        ["SemanticConditionOperand.DateOf"] = string.Empty,
        ["SemanticCommand.Calendar"] = string.Empty,
        ["SemanticCommandCalendar.TimeZone"] = "TimeZone",
        ["SemanticCommandCalendar.ContextMember"] = "ContextMember",
        ["SemanticValidationRule.ClockOperand"] = string.Empty
    };

    static readonly Dictionary<string, string> _applicationPaths = new(StringComparer.Ordinal)
    {
        ["SemanticApplication.TimeZone"] = "Application.TimeZone",
        ["SemanticTimeZone.Id"] = "Application.TimeZone.Id",
        ["SemanticTimeZone.Configurable"] = "Application.TimeZone.Configurable",
        ["SemanticApplication.ContextMembers"] = "Application.ContextMembers"
    };

    enum ClockRoot
    {
        Either,
        Condition,
        Validation,
        Projected,
        Mapping,
        Calendar
    }

    internal static EsmSupportStanding Known(EsmSupportStanding standing, ExecutableSemanticModel model) =>
        Known(standing, model.Application, runtime: false);

    internal static EsmSupportStanding KnownAtRuntime(EsmSupportStanding standing, ExecutableSemanticModel model) =>
        Known(standing, model.Application, runtime: true);

    static EsmSupportStanding Known(EsmSupportStanding standing, SemanticApplication application, bool runtime) =>
        standing with { UnknownMembers = [.. standing.UnknownMembers.Where(member => !Admits(application, member, runtime))] };

    static bool Admits(SemanticApplication application, SemanticUnknownMember member, bool runtime)
    {
        if (string.IsNullOrEmpty(member.Path)) return false;
        if (_applicationPaths.TryGetValue(member.Member, out var applicationPath)) return IsApplicationMember(application, member, applicationPath, runtime);
        if (member.Member == "SemanticSpecification.GivenTimeZone") return AdmitsGivenTimeZone(application, member, runtime);
        if (!_clockPaths.TryGetValue(member.Member, out var suffix)) return false;
        var owner = new FindingPath(member.Path.Split('.'), suffix, Root(member.Member), member.Member).ResolveCommand(application);
        return owner is not null && MatchesOwner(owner, member.Owner) && SupportsCommand(application, owner.Command, runtime);
    }

    static bool SupportsCommand(SemanticApplication application, SemanticCommand command, bool runtime) => runtime
        ? SemanticCommandClockSupport.SupportsAtRuntime(application, command)
        : SemanticCommandClockSupport.Supports(application, command);

    static bool AdmitsGivenTimeZone(SemanticApplication application, SemanticUnknownMember member, bool runtime) =>
        SemanticCommandClockSupport.RuntimeCalendar(application) &&
        new FindingPath(member.Path.Split('.'), string.Empty, ClockRoot.Either, member.Member).MatchesGivenTimeZone(application, member.Owner, runtime);

    static ClockRoot Root(string member) => member switch
    {
        "SemanticClockExpression.Operand" or "SemanticClockExpression.Type" or "SemanticExpressionKind.Clock" => ClockRoot.Mapping,
        "SemanticConditionOperand.Clock" => ClockRoot.Condition,
        "SemanticValidationRule.ClockOperand" => ClockRoot.Validation,
        "SemanticConditionOperand.DateOf" => ClockRoot.Projected,
        "SemanticCommand.Calendar" or "SemanticCommandCalendar.TimeZone" or "SemanticCommandCalendar.ContextMember" => ClockRoot.Calendar,
        _ => ClockRoot.Either
    };

    static bool IsApplicationMember(SemanticApplication application, SemanticUnknownMember member, string path, bool runtime) =>
        member.Owner == application.Id && string.Equals(member.Path, path, StringComparison.Ordinal) &&
        (runtime || member.Member == "SemanticApplication.ContextMembers"
            ? SemanticCommandClockSupport.RuntimeCalendar(application)
            : SemanticCommandClockSupport.RenderableCalendar(application));

    static bool MatchesOwner(CommandOwner owner, SemanticId identity) => identity == owner.Command.Id || identity == owner.Slice.Id;

    sealed record CommandOwner(SemanticSlice Slice, SemanticCommand Command);

    /// <summary>
    /// Follows the property/index grammar emitted by SemanticUnknownMembers.Walker; no identity-based search or reflection fallback.
    /// </summary>
    /// <param name="segments">The dot-separated segments of the finding path.</param>
    /// <param name="suffix">The expected leaf segment after the clock segment, or empty when the finding is the clock itself.</param>
    /// <param name="root">The positions in which the member can represent a clock.</param>
    /// <param name="member">The exact audited member, including an enum value when applicable.</param>
    sealed class FindingPath(string[] segments, string suffix, ClockRoot root, string member)
    {
        internal CommandOwner? ResolveCommand(SemanticApplication application) =>
            ResolveSlice(application) is { } owner ? InSlice(owner.Slice, owner.Position) : null;

        internal bool MatchesGivenTimeZone(SemanticApplication application, SemanticId identity, bool runtime)
        {
            if (ResolveSlice(application) is not { } owner || At(owner.Slice.Specifications, owner.Position, "Specifications") is not { } specification) return false;
            if (identity != owner.Slice.Id && identity != specification.Id) return false;
            if (!IsGivenTimeZoneLeaf(owner.Position + 1) || !SemanticCommandClockSupport.Iana(specification.GivenTimeZone)) return false;
            return runtime || SpecifiesContextCalendar(owner.Slice, specification) ||
                (specification.When is null && !specification.ThenQueries.IsEmpty && specification.ThenQueries.All(expected =>
                    owner.Slice.Queries.Any(query => query.Id == expected.Query && query.Calendar is not null)));
        }

        static bool SpecifiesContextCalendar(SemanticSlice slice, SemanticSpecification specification) => specification.When is { } when &&
            slice.Commands.Any(command => command.Id == when.Command && SemanticCommandClockSupport.ContextMember(command) is not null);

        static bool Index(string segment, string name, out int index)
        {
            index = 0;
            if (!segment.StartsWith(name + "[", StringComparison.Ordinal) || !segment.EndsWith(']')) return false;
            var digits = segment.AsSpan(name.Length + 1, segment.Length - name.Length - 2);
            return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out index) && (digits.Length == 1 || digits[0] != '0');
        }

        (SemanticSlice Slice, int Position)? ResolveSlice(SemanticApplication application)
        {
            if (!Has(0, "Application")) return null;
            var module = At(application.Modules, 1, "Modules");
            var feature = module is null ? null : At(module.Features, 2, "Features");
            return feature is null ? null : InFeature(feature, 3);
        }

        (SemanticSlice Slice, int Position)? InFeature(SemanticFeature feature, int position)
        {
            var nested = At(feature.Features, position, "Features");
            if (nested is not null) return InFeature(nested, position + 1);
            var slice = At(feature.Slices, position, "Slices");
            return slice is null ? null : (slice, position + 1);
        }

        CommandOwner? InSlice(SemanticSlice slice, int position)
        {
            var command = At(slice.Commands, position, "Commands");
            return command is not null && InCommand(command, position + 1) ? new(slice, command) : null;
        }

        bool IsGivenTimeZoneLeaf(int position) => Has(position, "GivenTimeZone") && segments.Length == position + 1;

        bool InCommand(SemanticCommand command, int position)
        {
            if (root == ClockRoot.Calendar) return InCalendar(command, position);
            var rule = At(command.Validations, position, "Validations");
            if (rule is not null) return InValidation(rule, position + 1);
            if (root is ClockRoot.Either or ClockRoot.Mapping && InMapping(command, position)) return true;
            var condition = Condition(command, position);
            return condition is not null && InCondition(condition, position + 2);
        }

        bool InMapping(SemanticCommand command, int position)
        {
            var produced = At(command.Produces, position, "Produces");
            var mapping = produced is null ? null : At(produced.Mappings, position + 1, "Mappings");
            if (mapping?.Source is not SemanticClockExpression clock || !Has(position + 2, "Source")) return false;
            var leaf = position + 3;
            return member switch
            {
                "SemanticExpressionKind.Clock" => Has(leaf, "Kind") && segments.Length == leaf + 1,
                "SemanticClockExpression.Type" => Has(leaf, "Type") && segments.Length == leaf + 1,
                _ => Has(leaf, "Operand") && EnumValue(clock.Operand) && EndClock(leaf)
            };
        }

        bool InCalendar(SemanticCommand command, int position) =>
            command.Calendar is not null && Has(position, "Calendar") && EndClock(position) &&
            (member != "SemanticCommandCalendar.ContextMember" || SemanticCommandClockSupport.ContextMember(command) is not null);

        SemanticCondition? Condition(SemanticCommand command, int position)
        {
            var requirement = At(command.Requirements, position, "Requirements");
            if (requirement is not null) return Has(position + 1, "Condition") ? requirement.Condition : null;
            var produced = At(command.Produces, position, "Produces");
            return Has(position + 1, "When") ? produced?.When : null;
        }

        bool InCondition(SemanticCondition condition, int position)
        {
            if (condition is SemanticLogicalCondition logical) return InLogical(logical, position);
            if (condition is not SemanticComparison comparison) return false;
            var operand = Side(comparison.Left, comparison.Right, position);
            if (operand is null) return false;
            return root == ClockRoot.Projected
                ? operand.DateOf && Has(position + 1, "DateOf") && segments.Length == position + 2
                : Clock(operand, position + 1);
        }

        bool InLogical(SemanticLogicalCondition logical, int position)
        {
            var nested = Side(logical.Left, logical.Right, position);
            return nested is not null && InCondition(nested, position + 1);
        }

        bool InValidation(SemanticValidationRule rule, int position) =>
            root is ClockRoot.Either or ClockRoot.Validation && rule.ClockOperand is not null && Has(position, "ClockOperand") && EnumValue(rule.ClockOperand) && EndClock(position);

        bool Clock(SemanticConditionOperand operand, int position) =>
            root is ClockRoot.Either or ClockRoot.Condition && operand.Clock is not null && Has(position, "Clock") && EnumValue(operand.Clock) && EndClock(position);

        bool EnumValue(SemanticClockOperand clock) => member switch
        {
            "SemanticClockKind.Now" => clock.Kind == SemanticClockKind.Now,
            "SemanticClockKind.Today" => clock.Kind == SemanticClockKind.Today,
            "SemanticClockUnit.Day" => clock.Unit == SemanticClockUnit.Day,
            "SemanticClockUnit.Hour" => clock.Unit == SemanticClockUnit.Hour,
            "SemanticClockUnit.Minute" => clock.Unit == SemanticClockUnit.Minute,
            _ => true
        };

        bool EndClock(int position) => suffix switch
        {
            "" => segments.Length == position + 1,
            "AmountFrom.Property" => AmountReferenceLeaf(position, "Property"),
            "AmountFrom.Read" => AmountReferenceLeaf(position, "Read"),
            _ => segments.Length == position + 2 && Has(position + 1, suffix)
        };

        bool AmountReferenceLeaf(int position, string leaf) =>
            segments.Length == position + 3 && Has(position + 1, "AmountFrom") && Has(position + 2, leaf);

        T? Side<T>(T left, T right, int position)
            where T : class => Segment(position) switch
            {
                "Left" => left,
                "Right" => right,
                _ => null
            };

        T? At<T>(ImmutableArray<T> values, int position, string name)
            where T : class
        {
            if (values.IsDefaultOrEmpty || position >= segments.Length) return null;
            return Index(segments[position], name, out var index) && index < values.Length ? values[index] : null;
        }

        bool Has(int position, string value) => string.Equals(Segment(position), value, StringComparison.Ordinal);

        string? Segment(int position) => position < segments.Length ? segments[position] : null;
    }
}
