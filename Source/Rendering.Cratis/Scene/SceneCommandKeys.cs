// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Scene;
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
    readonly CommandSceneKeys _keys;

    SceneCommandKeys(SemanticApplicationContext context) => _keys = CommandSceneKeys.Allocate(context.Application);

    /// <summary>
    /// Gets the key of each command, by command identity.
    /// </summary>
    public IReadOnlyDictionary<SemanticId, string> Keys => _keys.Keys;

    /// <summary>
    /// Gets the keys several commands would share, with those commands.
    /// </summary>
    public IReadOnlyList<(string Key, IReadOnlyList<SemanticCommand> Commands)> Collisions => _keys.Collisions;

    /// <summary>
    /// Gets a value indicating whether any command name is shared.
    /// </summary>
    public bool HasSharedNames => _keys.HasSharedNames;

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
    /// Gets the scope a screen's command references resolve within.
    /// </summary>
    /// <param name="name">The screen name.</param>
    /// <param name="path">The modules and features the screen was declared in, outermost first.</param>
    /// <param name="owner">The qualified path of the slice owning the screen in the Scene, if any.</param>
    /// <returns>The module, feature and slice names of the scope, outermost first.</returns>
    public string[] ScopeOf(string? name, IReadOnlyList<string> path, string? owner) => _keys.ScopeOf(name, path, owner);

    /// <summary>
    /// Resolves a command reference to the key of the command it names.
    /// </summary>
    /// <param name="reference">The authored reference.</param>
    /// <param name="scope">The module, feature and slice names the reference is made from, outermost first.</param>
    /// <returns>The resolution.</returns>
    public CommandSceneResolution Resolve(string reference, IReadOnlyList<string> scope) => _keys.Resolve(reference, scope);
}
