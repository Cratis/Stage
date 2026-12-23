// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Screenplay.Syntax;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// Carries only Screenplay's inferred, hidden required inputs to Scene. In particular, editing a field in a form
/// must not turn into a read-only binding to the selected item.
/// </summary>
internal sealed class ItemFormActionInputs
{
    readonly ApplicationSyntax _application;
    readonly ILookup<string, (CommandSyntax Command, string[] Scope)> _commands;

    ItemFormActionInputs(ApplicationSyntax application)
    {
        _application = application;
        _commands = application.Modules.SelectMany(module => CommandsIn(module.Features, [module.Name]))
            .ToLookup(entry => entry.Command.Name, StringComparer.Ordinal);
    }

    internal static ApplicationSyntax Apply(ApplicationSyntax application)
    {
        if (!application.Modules.Any(module => module.Forms?.Any() == true)) return application;

        // These entry points receive parser/merge trees with a distinct SliceSyntax at each declaration.
        // Resolve indexes and visits those same nodes, so its by-reference slice lookup is unambiguous.
        return ScreenActionSubjects.Resolve(application).Value is { } effective ? new ItemFormActionInputs(application).Project(effective) : application;
    }

    // Resolve preserves order and structure within slice-owned screens. Pair the trees, copying the authored
    // nodes (and their locations) instead of copying the compiler's effective subjects or other action kinds.
    ApplicationSyntax Project(ApplicationSyntax effective) => _application with
    {
        Modules = _application.Modules.Zip(effective.Modules, (module, resolved) => module with
        {
            Features = Features(module.Features, resolved.Features, [module.Name], FirstFormByCommand.In(module.Forms ?? [], form => form.For)).ToArray()
        }).ToArray()
    };

    IEnumerable<FeatureSyntax> Features(
        IEnumerable<FeatureSyntax> authored,
        IEnumerable<FeatureSyntax> effective,
        string[] parent,
        IReadOnlyDictionary<string, FormSyntax> forms) => authored.Zip(effective, (feature, resolved) =>
    {
        string[] path = [.. parent, feature.Name];
        return feature with
        {
            Slices = feature.Slices.Zip(resolved.Slices, (slice, resolvedSlice) => slice with
            {
                Screens = slice.Screens.Zip(resolvedSlice.Screens, (screen, resolvedScreen) => Screen(screen, resolvedScreen, [.. path, slice.Name], forms)).ToArray()
            }).ToArray(),
            Features = Features(feature.Features, resolved.Features, path, forms).ToArray()
        };
    });

    ScreenSyntax Screen(ScreenSyntax authored, ScreenSyntax effective, string[] scope, IReadOnlyDictionary<string, FormSyntax> forms)
    {
        if (forms.Count == 0) return authored;

        // Scene only discovers forms from the actions in the screen's main directives, not from contributions or component slots.
        var commands = FormCommands(authored.Directives).ToHashSet(StringComparer.Ordinal);
        if (commands.Count == 0) return authored;

        return authored with
        {
            Directives = Directives(authored.Directives, effective.Directives, Bind),
            Contributions = authored.Contributions.Zip(effective.Contributions, (contribution, resolved) => contribution with
            {
                Directives = Directives(contribution.Directives, resolved.Directives, Bind)
            }).ToArray()
        };

        ScreenActionSyntax Bind(ScreenActionSyntax action, ScreenActionSyntax inferred) =>
            action.Subject == ScreenActionSubjectKind.Item && commands.Contains(action.Command) && forms.TryGetValue(action.Command, out var form)
                ? Action(action, inferred, form, scope)
                : action;
    }

    ScreenActionSyntax Action(ScreenActionSyntax authored, ScreenActionSyntax effective, FormSyntax form, string[] scope)
    {
        var fields = form.Fields.ToArray();
        // An empty authored field list falls back to the command's fields in both Stage paths.
        if (fields.Length == 0 || Command(authored.Command, scope) is not { } command) return authored;

        var hidden = command.Properties.Where(input => !input.IsGenerated && !input.Type.IsOptional &&
            !fields.Any(field => Shows(field.Property, input.Name) || Shows(field.From, input.Name)))
            .Select(input => input.Name).ToHashSet(StringComparer.Ordinal);
        var existing = authored.Inputs.Select(input => input.Name).ToHashSet(StringComparer.Ordinal);
        var additions = effective.Inputs.Where(input => hidden.Contains(input.Name) && !existing.Contains(input.Name)).ToArray();
        return additions.Length == 0 ? authored : authored with { Inputs = [.. authored.Inputs, .. additions] };
    }

    CommandSyntax? Command(string reference, string[] scope)
    {
        // Only the command contract is looked up here (required/generated). The compiler alone chooses row fields.
        var candidates = Candidates(reference, scope);
        if (candidates.Length == 0 && _application.Imports.Where(import => import.Name == reference).Take(2).ToArray() is [var import])
        {
            candidates = Candidates(import.QualifiedName, scope);
        }

        return candidates is [var candidate] ? candidate.Command : null;
    }

    (CommandSyntax Command, string[] Scope)[] Candidates(string reference, string[] scope)
    {
        var names = reference.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (names.Length == 0) return [];
        var candidates = _commands[names[^1]];
        if (names.Length > 1)
        {
            var qualifier = names[..^1];
            return [.. candidates.Where(candidate => candidate.Scope.TakeLast(qualifier.Length).SequenceEqual(qualifier, StringComparer.Ordinal))];
        }

        for (var depth = scope.Length; depth >= 0; depth--)
        {
            var matches = candidates.Where(candidate => candidate.Scope.Length >= depth && candidate.Scope.Take(depth).SequenceEqual(scope.Take(depth), StringComparer.Ordinal)).ToArray();
            if (matches.Length > 0) return matches;
        }

        return [];
    }

    static ScreenDirectiveSyntax[] Directives(
        IEnumerable<ScreenDirectiveSyntax> original,
        IEnumerable<ScreenDirectiveSyntax> resolved,
        Func<ScreenActionSyntax, ScreenActionSyntax, ScreenActionSyntax> bind) =>
        [.. original.Zip(resolved, (node, inferred) => Directive(node, inferred, bind))];

    static ScreenDirectiveSyntax Directive(
        ScreenDirectiveSyntax original,
        ScreenDirectiveSyntax resolved,
        Func<ScreenActionSyntax, ScreenActionSyntax, ScreenActionSyntax> bind) => (original, resolved) switch
    {
        (ScreenActionSyntax action, ScreenActionSyntax inferred) => bind(action, inferred),
        (ScreenSectionSyntax section, ScreenSectionSyntax inferred) => section with { Directives = Directives(section.Directives, inferred.Directives, bind) },
        (ScreenSlotSyntax slot, ScreenSlotSyntax inferred) => RewriteSlot(slot, inferred, bind),
        (ScreenTemplateReferenceSyntax template, ScreenTemplateReferenceSyntax inferred) => template with { Slots = template.Slots.Zip(inferred.Slots, (slot, inferredSlot) => RewriteSlot(slot, inferredSlot, bind)).ToArray() },
        (ScreenComponentSyntax component, ScreenComponentSyntax inferred) => component with { Slots = component.Slots.Zip(inferred.Slots, (slot, inferredSlot) => slot with { Directives = Directives(slot.Directives, inferredSlot.Directives, bind) }).ToArray() },
        _ => original
    };

    static ScreenSlotSyntax RewriteSlot(
        ScreenSlotSyntax slot,
        ScreenSlotSyntax resolved,
        Func<ScreenActionSyntax, ScreenActionSyntax, ScreenActionSyntax> bind) =>
        slot with { Directives = Directives(slot.Directives, resolved.Directives, bind) };

    static bool Shows(string? field, string input) =>
        field == input || field?.StartsWith($"{input}.", StringComparison.Ordinal) == true;

    static IEnumerable<(CommandSyntax Command, string[] Scope)> CommandsIn(IEnumerable<FeatureSyntax> features, string[] parent) =>
        features.SelectMany(feature => feature.Slices.SelectMany(slice => slice.Commands.Select(command => (command, (string[])[.. parent, feature.Name, slice.Name])))
            .Concat(CommandsIn(feature.Features, [.. parent, feature.Name])));

    static IEnumerable<string> FormCommands(IEnumerable<ScreenDirectiveSyntax> directives) => directives.SelectMany(directive => directive switch
    {
        ScreenActionSyntax action => [action.Command],
        ScreenSectionSyntax section => FormCommands(section.Directives),
        ScreenSlotSyntax slot => FormCommands(slot.Directives),
        ScreenTemplateReferenceSyntax template => template.Slots.SelectMany(slot => FormCommands(slot.Directives)),
        _ => []
    });
}
