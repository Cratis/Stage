// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Scene;

/// <summary>
/// Allocates the key a generated application's Scene, bindings and Stage routes refer to each command by, and resolves
/// authored command references to those keys.
/// </summary>
/// <remarks>
/// A command whose authored name is unique in the application keeps that name as its key. Commands sharing a name
/// are keyed by their qualified slice path - the authored module, feature and slice names and the command name,
/// joined by a full stop - so each binds to its own slice's proxy and route. Keys are allocated over every slice of the
/// application, independently of which slices' user interface is composed, so a command keeps its key across scoped
/// plans. Names that carry a full stop can make two keys equal; <see cref="Collisions"/> reports them, and a plan
/// refuses rather than bind one key to several commands.
/// </remarks>
internal sealed class SceneCommandKeys
{
    readonly Dictionary<string, Located[]> _shared;
    readonly HashSet<string> _allocated;

    SceneCommandKeys(SemanticApplicationContext context)
    {
        var located = context.AllSlices
            .SelectMany(slice => slice.Slice.Commands.Select(command => (Command: command, Segments: Segments(slice))))
            .ToArray();
        _shared = located.GroupBy(_ => _.Command.Name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .ToDictionary(group => group.Key, group => group.Select(_ => new Located(_.Command, _.Segments, Qualified(_.Segments, _.Command))).ToArray(), StringComparer.Ordinal);
        Keys = located.ToDictionary(
            _ => _.Command.Id,
            _ => _shared.ContainsKey(_.Command.Name) ? Qualified(_.Segments, _.Command) : _.Command.Name);
        _allocated = Keys.Values.ToHashSet(StringComparer.Ordinal);
        Collisions = [.. located.GroupBy(_ => Keys[_.Command.Id], StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => (group.Key, (IReadOnlyList<SemanticCommand>)[.. group.Select(_ => _.Command)]))];
    }

    /// <summary>
    /// Gets the key of each command, by command identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, string> Keys { get; }

    /// <summary>
    /// Gets every key allocated to more than one command, with the commands sharing it.
    /// </summary>
    public IReadOnlyList<(string Key, IReadOnlyList<SemanticCommand> Commands)> Collisions { get; }

    /// <summary>
    /// Gets a value indicating whether any command name is shared, so that some command is keyed by its qualified path.
    /// </summary>
    public bool HasSharedNames => _shared.Count > 0;

    /// <summary>
    /// Allocates the keys of every command in the application.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <returns>The allocated keys.</returns>
    public static SceneCommandKeys Allocate(SemanticApplicationContext context) => new(context);

    /// <summary>
    /// Allocates the key of every command in the application.
    /// </summary>
    /// <param name="context">The indexed semantic application.</param>
    /// <returns>The key of each command, by command identity.</returns>
    public static IReadOnlyDictionary<SemanticId, string> For(SemanticApplicationContext context) => Allocate(context).Keys;

    /// <summary>
    /// Gets the module, feature and slice names of a slice, outermost first.
    /// </summary>
    /// <param name="slice">The located slice.</param>
    /// <returns>The segments the Scene qualifies the slice by.</returns>
    public static string[] Segments(LocatedSemanticSlice slice) =>
        [slice.Module.Name, .. slice.FeaturePath.Select(feature => feature.Name), slice.Slice.Name];

    /// <summary>
    /// Resolves an authored command reference to the key of the command it names.
    /// </summary>
    /// <param name="reference">The authored reference: a command name, or a name qualified by its trailing slice path.</param>
    /// <param name="scope">The module, feature and slice names the reference was authored in, outermost first; empty when unknown.</param>
    /// <returns>
    /// The key when the reference names a command whose key differs from the reference, nothing when the reference is already a key or
    /// names no shared command, and the candidate keys when the reference is ambiguous.
    /// </returns>
    public Resolution Resolve(string reference, IReadOnlyList<string> scope)
    {
        if (_allocated.Contains(reference) && !_shared.ContainsKey(reference)) return Resolution.Unchanged;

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

        var separator = reference.LastIndexOf('.');
        if (separator < 0 || !_shared.TryGetValue(reference[(separator + 1)..], out var named)) return Resolution.Unchanged;

        var matches = named.Where(candidate => candidate.Key.EndsWith($".{reference}", StringComparison.Ordinal)).ToArray();
        return matches.Length switch
        {
            0 => Resolution.Unchanged,
            1 => matches[0].Key == reference ? Resolution.Unchanged : new(matches[0].Key, []),
            _ => new(null, [.. matches.Select(_ => _.Key)])
        };
    }

    static string Qualified(string[] segments, SemanticCommand command) => string.Join('.', [.. segments, command.Name]);

    /// <summary>
    /// The outcome of resolving an authored command reference.
    /// </summary>
    /// <param name="Key">The key to refer to the command by, when it differs from the reference.</param>
    /// <param name="Candidates">The keys of the commands an ambiguous reference could name; empty otherwise.</param>
    internal sealed record Resolution(string? Key, IReadOnlyList<string> Candidates)
    {
        /// <summary>
        /// Gets the resolution of a reference that is kept as authored.
        /// </summary>
        public static Resolution Unchanged { get; } = new(null, []);

        /// <summary>
        /// Gets a value indicating whether the reference names several commands.
        /// </summary>
        public bool IsAmbiguous => Candidates.Count > 0;
    }

    sealed record Located(SemanticCommand Command, string[] Segments, string Key);
}
