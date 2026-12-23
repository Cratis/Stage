// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.Semantics;

namespace Cratis.Stage.Rendering.Cratis.Realization;

/// <summary>
/// Carries one validated origin import in the Cratis profile.
/// </summary>
/// <param name="ProjectPath">The relative contracts project path.</param>
/// <param name="Manifest">The canonical contract description.</param>
internal sealed record OriginContractsReference(string ProjectPath, OriginContractsManifest Manifest);
