// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Semantics;

internal interface ISemanticFactReader
{
    /// <summary>
    /// Reads the facts other writers appended.
    /// </summary>
    /// <param name="from">The first sequence number to read.</param>
    /// <param name="through">The last sequence number to read.</param>
    /// <returns>The facts and the number of records they were read from.</returns>
    /// <exception cref="SemanticFactReadFailed">The facts could not be fetched. Any other exception means the history itself cannot be used.</exception>
    Task<SemanticLogSuffix> Read(ulong from, ulong through);
}
