// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using Cratis.Stage.Rendering.Cratis.Semantics.Policies;

namespace Cratis.Stage.Rendering.Cratis;

static class CratisSafetyCodes
{
    internal static FrozenSet<string> All { get; } = new[]
    {
        "STAGE-CRATIS-001", "STAGE-ESM-016", "STAGE-ESM-015", ConflictingPolicyBindings.Code, "STAGE-ESM-006", "STAGE-ESM-040", "STAGE-ESM-056"
    }.ToFrozenSet(StringComparer.Ordinal);
}
