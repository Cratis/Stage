// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

internal sealed partial class SemanticRuntime : ISemanticGraphAccess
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

    /// <inheritdoc/>
    public async Task<SemanticGraphAccess> Decide(
        SemanticGraphQuery query,
        SemanticCaller caller,
        IReadOnlyDictionary<string, SemanticValue> arguments,
        SemanticGraphFoldRequest? rows = null)
    {
        await _gate.WaitAsync();
        try
        {
            // Instances are supplied only from a world that was read; an empty array would say that every instance is missing.
            var isCurrent = await TryBringUpToDate();
            var application = Plan.Model.Application;
            var readModels = SemanticRecordedStatePolicies.ReadModelsOf(query.Authorization, application).ToHashSet();
            var access = isCurrent && SemanticRecordedStatePolicies.AreComputable(query, Plan, _bodies)
                ? SemanticRecordedStatePolicies.Decide(query, Plan, caller, arguments, [.. _world.ReadModels.Where(instance => readModels.Contains(instance.ReadModel))])
                : SemanticRecordedStatePolicies.DecideWithoutState(query, Plan, caller, arguments);

            // The rows come from the world that allowed the caller, so no change can slip in between.
            return access is SemanticGraphAccess.Allowed && isCurrent && rows is not null
                ? new SemanticGraphAccess.Allowed(SemanticGraphQueries.Rows(application, SemanticGraphFold.Fold(application, _world.Facts), rows.Query, rows.Arguments))
                : access;
        }
        finally
        {
            _gate.Release();
        }
    }

    // Says only whether the world is current: why it is not can hold the store's own words, which an authorization decision must not repeat.
    async Task<bool> TryBringUpToDate()
    {
        try
        {
            InitializeWorld();
        }
        catch (Exception)
        {
            return false;
        }

        return FaultReason is null && (_appender is not ISemanticFactTail tail || await Refresh(tail));
    }
}
