// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Semantics;

internal sealed partial class SemanticRuntime
{
    public async Task<SemanticGraphReadBack?> Graph(string name)
    {
        await _gate.WaitAsync();
        try
        {
            InitializeWorld();
            if (FaultReason is not null)
            {
                return null;
            }

            if (_appender is ISemanticFactTail tail && !await Refresh(tail))
            {
                ThrowIfUnread();
                return null;
            }

            return SemanticGraphFold.Project(Plan.Model.Application, name, _world.Facts);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<Dictionary<string, SemanticValue>>?> Query(SemanticGraphQuery query, IReadOnlyDictionary<string, string?> arguments)
    {
        await _gate.WaitAsync();
        try
        {
            InitializeWorld();
            if (FaultReason is not null)
            {
                return null;
            }

            if (_appender is ISemanticFactTail tail && !await Refresh(tail))
            {
                ThrowIfUnread();
                return null;
            }

            var application = Plan.Model.Application;
            return SemanticGraphQueries.Rows(application, SemanticGraphFold.Fold(application, _world.Facts), query, arguments);
        }
        finally
        {
            _gate.Release();
        }
    }
}
