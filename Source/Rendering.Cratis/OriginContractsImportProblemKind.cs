// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>
/// Names why an origin contracts import cannot be used.
/// </summary>
public enum OriginContractsImportProblemKind
{
    /// <summary>The reason is not known.</summary>
    Unknown = 0,

    /// <summary>There are more imports than the limit, so none of them was read.</summary>
    TooManyImports = 1,

    /// <summary>The import has no manifest, or its manifest is malformed, of an unsupported version or over a limit.</summary>
    InvalidManifest = 2,

    /// <summary>The project path is not a plain relative path with forward slashes, or is too long.</summary>
    InvalidProjectPath = 3,

    /// <summary>The project path does not end with the project file name recorded in the manifest.</summary>
    ProjectMismatch = 4,

    /// <summary>An earlier import already supplies a manifest for the same event store.</summary>
    DuplicateEventStore = 5
}
