// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// The key a Scene, its bindings, its routes and its authored field choices refer to each command by, and the resolution of a
/// Scene's command references to those keys.
/// </summary>
/// <remarks>
/// A command whose authored name is unique in the application keeps that name as its key. Commands sharing a name are keyed
/// by their qualified slice path - the authored module, feature and slice names and the command name, joined by a full stop.
/// A reference by a shared name resolves to the command the nearest enclosing scope of the referencing screen declares.
/// </remarks>
[SuppressMessage("Design", "MA0182", Justification = "Used by the host, the Stage API and the Cratis renderer through InternalsVisibleTo.")]
internal sealed class CommandSceneKeys
{
    readonly Dictionary<string, Located[]> _shared;
    readonly HashSet<string> _allocated;
    readonly Dictionary<string, (SemanticSlice Slice, string[] Segments)> _owners;

    CommandSceneKeys(SemanticApplication application)
    {
        var slices = application.Modules
            .SelectMany(module => module.Features.SelectMany(feature => Slices(feature, [module.Name])))
            .Select(entry => (entry.Slice, Segments: (string[])[.. entry.Path, entry.Slice.Name]))
            .ToArray();
        var located = slices
            .SelectMany(entry => entry.Slice.Commands.Select(command => (Command: command, entry.Segments)))
            .ToArray();
        var shared = located.GroupBy(entry => entry.Command.Name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);

        Keys = located.ToDictionary(
            entry => entry.Command.Id,
            entry => shared.Contains(entry.Command.Name) ? Qualified(entry.Segments, entry.Command.Name) : entry.Command.Name);
        _shared = located.Where(entry => shared.Contains(entry.Command.Name))
            .GroupBy(entry => entry.Command.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(entry => new Located(entry.Command, entry.Segments, Keys[entry.Command.Id])).ToArray(), StringComparer.Ordinal);
        _allocated = Keys.Values.ToHashSet(StringComparer.Ordinal);
        _owners = slices
            .GroupBy(entry => string.Join('.', entry.Segments), StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
        Collisions = [.. located.GroupBy(entry => Keys[entry.Command.Id], StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => (group.Key, (IReadOnlyList<SemanticCommand>)[.. group.Select(entry => entry.Command)]))];
    }

    /// <summary>
    /// Gets the key of each command, by command identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, string> Keys { get; }

    /// <summary>
    /// Gets the keys several commands would share, with those commands.
    /// </summary>
    public IReadOnlyList<(string Key, IReadOnlyList<SemanticCommand> Commands)> Collisions { get; }

    /// <summary>
    /// Gets a value indicating whether any command name is shared.
    /// </summary>
    public bool HasSharedNames => _shared.Count > 0;

    /// <summary>
    /// Gets the command names several commands share.
    /// </summary>
    public IEnumerable<string> SharedNames => _shared.Keys;

    /// <summary>
    /// Allocates the keys of every command in the application.
    /// </summary>
    /// <param name="application">The semantic application.</param>
    /// <returns>The allocated keys.</returns>
    public static CommandSceneKeys Allocate(SemanticApplication application) => new(application);

    /// <summary>
    /// Allocates the key of every command in the application.
    /// </summary>
    /// <param name="application">The semantic application.</param>
    /// <returns>The key of each command, by command identity.</returns>
    public static IReadOnlyDictionary<SemanticId, string> For(SemanticApplication application) => Allocate(application).Keys;

    /// <summary>
    /// Qualifies a command name by the slice that declares it.
    /// </summary>
    /// <param name="segments">The module, feature and slice names of the declaring slice, outermost first.</param>
    /// <param name="name">The command name.</param>
    /// <returns>The qualified key.</returns>
    public static string Qualified(IEnumerable<string> segments, string name) => string.Join('.', [.. segments, name]);

    /// <summary>
    /// Gets the scope a screen's command references resolve within.
    /// </summary>
    /// <param name="name">The screen name.</param>
    /// <param name="path">The modules and features the screen was declared in, outermost first.</param>
    /// <param name="owner">The qualified path of the slice owning the screen in the Scene, if any.</param>
    /// <returns>The module, feature and slice names of the scope, outermost first.</returns>
    /// <remarks>
    /// A slice's own screen resolves within that slice. A free screen resolves where it is declared - its path - not within the
    /// slice that adopts it and owns it in the Scene, as Screenplay resolves it.
    /// </remarks>
    public string[] ScopeOf(string? name, IReadOnlyList<string> path, string? owner)
    {
        if (owner is null || !_owners.TryGetValue(owner, out var slice)) return [.. path];

        var declaredBySlice = slice.Slice.Screens.Any(candidate => candidate.Name == name) && path.SequenceEqual(slice.Segments[..^1], StringComparer.Ordinal);
        return declaredBySlice ? slice.Segments : [.. path];
    }

    /// <summary>
    /// Resolves a command reference to the key of the command it names.
    /// </summary>
    /// <param name="reference">The authored reference: a command name, optionally qualified by a trailing slice path.</param>
    /// <param name="scope">The module, feature and slice names the reference is made from, outermost first.</param>
    /// <returns>The resolved key, or the candidate keys when the reference does not identify exactly one command.</returns>
    public CommandSceneResolution Resolve(string reference, IReadOnlyList<string> scope)
    {
        if (_allocated.Contains(reference) && !_shared.ContainsKey(reference)) return CommandSceneResolution.Unchanged;

        if (_shared.TryGetValue(reference, out var candidates))
        {
            // The nearest enclosing scope that declares the name decides: the referencing slice, then its features, then its module.
            for (var depth = scope.Count; depth > 0; depth--)
            {
                var within = candidates.Where(candidate => candidate.Segments.Length >= depth && candidate.Segments.Take(depth).SequenceEqual(scope.Take(depth), StringComparer.Ordinal)).ToArray();
                if (within.Length == 1) return new(within[0].Key, []);
                if (within.Length > 1) return new(null, [.. within.Select(_ => _.Key)]);
            }

            return new(null, [.. candidates.Select(_ => _.Key)]);
        }

        // A shared name may itself contain full stops, so the reference is matched against the complete shared names it ends with
        // before its qualifier is checked. A qualification that matches none of the commands sharing the name identifies no
        // command, so it is as unresolvable as one matching several.
        var named = _shared.Where(shared => reference.EndsWith($".{shared.Key}", StringComparison.Ordinal)).SelectMany(shared => shared.Value).ToArray();
        if (named.Length == 0) return CommandSceneResolution.Unchanged;

        var matches = named.Where(candidate => candidate.Key.EndsWith($".{reference}", StringComparison.Ordinal)).ToArray();
        return matches.Length switch
        {
            0 => new(null, [.. named.Select(_ => _.Key)]),
            1 => matches[0].Key == reference ? CommandSceneResolution.Unchanged : new(matches[0].Key, []),
            _ => new(null, [.. matches.Select(_ => _.Key)])
        };
    }

    static IEnumerable<(SemanticSlice Slice, string[] Path)> Slices(SemanticFeature feature, string[] parent)
    {
        string[] path = [.. parent, feature.Name];
        return feature.Slices.Select(slice => (slice, path)).Concat(feature.Features.SelectMany(child => Slices(child, path)));
    }

    sealed record Located(SemanticCommand Command, string[] Segments, string Key);
}
