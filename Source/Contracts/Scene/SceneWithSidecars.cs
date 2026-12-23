// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;
using Cratis.Scene.Screenplay.Forward;

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// A Scene application carrying what Stage adds beside it.
/// </summary>
/// <remarks>
/// Scene has no application-level extension slot. A derived record keeps the sidecars on Scene's <c language="csharp">with</c> copies.
/// </remarks>
internal sealed record SceneWithSidecars : SceneApplication
{
    SceneWithSidecars(SceneApplication scene)
        : base(scene)
    {
    }

    /// <summary>
    /// Gets the values each enumeration query parameter an outlet filter sets can take, by <c language="text">Query.parameter</c>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? FilterValues { get; init; }

    /// <summary>
    /// Gets the queries that supply the choices of command form fields, by command and property.
    /// </summary>
    internal IReadOnlyDictionary<string, IReadOnlyDictionary<string, (string Query, string Show)>>? FieldChoices { get; init; }

    /// <summary>
    /// Gets the application as one that carries sidecars, keeping those it already has.
    /// </summary>
    /// <param name="scene">The Scene application.</param>
    /// <returns>The application with its sidecars.</returns>
    internal static SceneWithSidecars Of(SceneApplication scene) => scene as SceneWithSidecars ?? new SceneWithSidecars(scene);
}
