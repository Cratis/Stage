// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Specifications;

/// <summary>
/// Thrown when a reaction branch invokes an ability and the specification gives no answer for it.
/// </summary>
/// <param name="message">What the specification must give.</param>
public sealed class MissingReactionAbilityAnswer(string message) : Exception(message);
