// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Rendering.Cratis;

/// <summary>What claims the path of a planned artifact.</summary>
/// <param name="Kind">The kind of owner.</param>
/// <param name="Owner">The slice or specification; unset for other kinds.</param>
/// <param name="Description">The owner as a diagnostic names it.</param>
readonly record struct PathClaim(PathClaimKind Kind, SemanticId Owner, string Description);
