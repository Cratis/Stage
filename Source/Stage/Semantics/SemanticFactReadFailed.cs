// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Semantics;

/// <summary>
/// The outside facts could not be fetched. Nothing is known to be wrong with them, so a later read may succeed.
/// </summary>
/// <param name="failure">The failure of the read.</param>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "This exception is only an internal outcome marker between the fact reader and runtime.")]
internal sealed class SemanticFactReadFailed(Exception failure) : Exception(failure.Message, failure);
