// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Semantics;

namespace Cratis.Stage.Host.for_SemanticRuntime.given;

internal sealed class a_personal_fact_reader(a_semantic_fact_log log) : ISemanticPersonalFactReader
{
    readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal int Reads { get; private set; }

    internal CancellationToken Reading { get; private set; }

    // Completes when a read that is given an answer has been asked for.
    internal Task Asked => _asked.Task.WaitAsync(TimeSpan.FromSeconds(10));

    internal Task<ImmutableArray<SemanticFact>>? Answer { get; set; }

    public Task<ImmutableArray<SemanticFact>> Read(IReadOnlyCollection<SemanticId> events, ulong through, CancellationToken cancellationToken = default)
    {
        Reads++;
        Reading = cancellationToken;
        if (Answer is not null) _asked.TrySetResult();
        return Answer ?? Task.FromResult(log.Facts.Take((int)through + 1).Where(fact => events.Contains(fact.EventContract)).ToImmutableArray());
    }
}
