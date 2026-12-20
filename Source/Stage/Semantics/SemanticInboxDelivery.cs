// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Cratis.Stage.Semantics;

internal sealed record SemanticInboxDelivery(string Origin, ulong SequenceNumber)
{
    internal string OccurrenceId => $"stage-inbox:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Origin)))}:{SequenceNumber.ToString(CultureInfo.InvariantCulture)}";
}
