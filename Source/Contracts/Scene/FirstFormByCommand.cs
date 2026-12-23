// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Contracts.Scene;

internal static class FirstFormByCommand
{
    internal static Dictionary<string, TForm> In<TForm>(IEnumerable<TForm> forms, Func<TForm, string> command) =>
        forms.GroupBy(command, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
}
