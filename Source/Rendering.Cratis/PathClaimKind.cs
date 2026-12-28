// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>The kinds of owner that can claim an artifact path.</summary>
enum PathClaimKind
{
    /// <summary>The sources do not prove one owner.</summary>
    Unknown = 0,

    /// <summary>A scaffold or shared file, which never gives way.</summary>
    Shared = 1,

    /// <summary>A slice, which gives way with everything proven to depend on it.</summary>
    Slice = 2,

    /// <summary>A specification, which gives way on its own.</summary>
    Specification = 3
}
