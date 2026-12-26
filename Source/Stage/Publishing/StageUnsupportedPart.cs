// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Publishing;

/// <summary>
/// A part of an exported model that Stage does not run. The rest of the model still runs.
/// </summary>
/// <param name="Kind">
/// The kind of part: <c language="text">command</c>, <c language="text">query</c>, <c language="text">readModel</c>, <c language="text">projection</c>, <c language="text">reaction</c>, <c language="text">trigger</c>,
/// <c language="text">stateMachine</c>, <c language="text">workflow</c>, <c language="text">specification</c> or <c language="text">layout</c>. Later versions can add kinds.
/// </param>
/// <param name="Artifact">The identifier of the part. It is the name of the part for the kinds that have no other identifier.</param>
/// <param name="Capability">The capability the part needs and Stage does not have.</param>
/// <param name="Reason">Why the part does not run.</param>
public sealed record StageUnsupportedPart(string Kind, string Artifact, string Capability, string Reason)
{
    /// <summary>
    /// Gets the name of the part, or <see langword="null"/> when it is not known. Show <see cref="Artifact"/> instead then.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets a value indicating whether the published host may run the part after all, because the export cannot check it:
    /// it depends on an implementation body or a component package that only the host has.
    /// </summary>
    public bool MayRunWhenPublished { get; init; }
}
