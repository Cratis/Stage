// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Rehearsals;

namespace Partners.GeneratedRehearsals;

/// <summary>
/// Opts the Staging rehearsal into merging its events into production. Merging is off for every rehearsal the model declares; it is
/// the application's decision, and merging deletes the rehearsal, which the next use recreates empty.
/// </summary>
public static partial class Registration
{
    static partial void Configure(string name, RehearsalBuilder rehearsal)
    {
        if (name == "Staging")
        {
            rehearsal.Chronicle(chronicle => chronicle.AllowMerge());
        }
    }
}
