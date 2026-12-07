// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Contracts.Scene;

/// <summary>
/// A layout the application declares and shows its screens in that the Stage frontend cannot draw.
/// </summary>
/// <param name="Name">The layout's name.</param>
/// <param name="Message">Why it cannot be drawn and what the browser shows instead.</param>
public sealed record UndrawnLayout(string Name, string Message);
