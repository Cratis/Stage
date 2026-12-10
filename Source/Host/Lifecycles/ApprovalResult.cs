// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Host.Lifecycles;

/// <summary>
/// What came of deciding an approval in the sandbox.
/// </summary>
public enum ApprovalResult
{
    /// <summary>
    /// No run was waiting at the approval.
    /// </summary>
    NotWaiting = 0,

    /// <summary>
    /// The decision was taken.
    /// </summary>
    Decided = 1,

    /// <summary>
    /// A different decision was already recorded for the approval.
    /// </summary>
    Conflict = 2
}
