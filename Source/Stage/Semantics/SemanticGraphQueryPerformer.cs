// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json;
using Cratis.Arc.Neo4j;
using Cratis.Arc.Queries;
using Cratis.DependencyInjection;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Api;
using Microsoft.AspNetCore.Http;
using Neo4j.Driver;
using Neo4jAccessMode = Neo4j.Driver.AccessMode;

namespace Cratis.Stage.Semantics;

/// <summary>
/// Serves a query that reads a graph: it lowers the declared pattern to Cypher, runs it over Arc's graph session and returns the rows as the declared read model.
/// A query that collects nested rows (ESM v54) is read as a Chronicle graph view instead, through <see cref="SemanticGraphViewReader"/>.
/// </summary>
/// <remarks>
/// The role check is the model's own policy evaluation, the same one the other queries use, so a graph query is no more open than the
/// policy it declares. A policy that reads recorded state is decided from the runtime's current world. A query that is observable is authorized
/// again and re-runs when the graph's projection writes, which Chronicle reports as a change in the world.
/// </remarks>
[IgnoreConvention]
internal sealed class SemanticGraphQueryPerformer : IQueryPerformer
{
    readonly SemanticGraphQuery _query;
    readonly SemanticGraph _graph;
    readonly SemanticReadModel _model;
    readonly IGraphSessionFactory? _sessions;
    readonly ISemanticGraphs? _graphs;
    readonly IHttpContextAccessor _context;
    readonly ISemanticRuntime _runtime;

    internal SemanticGraphQueryPerformer(
        Type type,
        string name,
        IEnumerable<string> location,
        ISemanticRuntime runtime,
        SemanticGraphQuery query,
        SemanticGraph graph,
        SemanticReadModel model,
        IGraphSessionFactory? sessions,
        ISemanticGraphs? graphs,
        IHttpContextAccessor context)
    {
        ReadModelType = type;
        Type = type;
        Name = name;
        FullyQualifiedName = $"{type.FullName}.{name}";
        Location = location;
        _runtime = runtime;
        _query = query;
        _graph = graph;
        _model = model;
        _sessions = sessions;
        _graphs = graphs;
        _context = context;
        Parameters = [];
        foreach (var argument in query.Arguments)
        {
            Parameters.Add(argument.Name, typeof(string));
        }
    }

    /// <inheritdoc/>
    public QueryName Name { get; }

    /// <inheritdoc/>
    public FullyQualifiedQueryName FullyQualifiedName { get; }

    /// <inheritdoc/>
    public Type Type { get; }

    /// <inheritdoc/>
    public Type ReadModelType { get; }

    /// <inheritdoc/>
    public IEnumerable<string> Location { get; }

    /// <inheritdoc/>
    public string? CustomRoute => null;

    /// <inheritdoc/>
    public IEnumerable<Type> Dependencies => [];

    /// <inheritdoc/>
    public QueryParameters Parameters { get; }

    /// <inheritdoc/>
    public bool AllowsAnonymousAccess => true;

    /// <inheritdoc/>
    public bool SupportsPaging => false;

    bool ReadsRecordedState => SemanticRecordedStatePolicies.AreUsedBy(_query.Authorization, _runtime.Plan.Model.Application);

    /// <inheritdoc/>
    public bool IsAuthorized(QueryContext context)
    {
        // Arc asks synchronously and answers with a denial only here, so a policy that reads recorded state has to wait for the current
        // world. What cannot be decided passes, and Perform refuses it as unsupported.
        var access = Decide(context, Caller()).GetAwaiter().GetResult();
        return access is SemanticGraphAccess.Allowed or SemanticGraphAccess.Undecided;
    }

    /// <inheritdoc/>
    public async ValueTask<object?> Perform(QueryContext context)
    {
        var caller = Caller();
        var many = _query.Cardinality == SemanticQueryCardinality.Many;
        var answer = await Read(context, caller, _context.HttpContext);
        if (_query.Delivery != SemanticQueryDelivery.Live || _runtime is not ISemanticWorldChanges changes)
        {
            if (many) return answer;
            return answer.Count > 0 ? answer[0] : null;
        }

        // A later answer is produced long after this request, so it is authorized and read with the caller and arguments captured now, and
        // has no response left to annotate.
        Func<Task<IReadOnlyList<object>>> read = () => Read(context, caller, null);
        var type = many ? typeof(IEnumerable<>).MakeGenericType(ReadModelType) : ReadModelType;
        return typeof(SemanticGraphQueryPerformer)
            .GetMethod(nameof(Live), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .MakeGenericMethod(type)
            .Invoke(this, [changes, read, ToAnswer(answer, many), many]);
    }

    static bool IsInHostNamespace(IGraphSession session) => string.Equals(session.Namespace, GraphDatabaseName.DefaultNamespace, StringComparison.Ordinal);

    SemanticLiveQuery<T> Live<T>(ISemanticWorldChanges changes, Func<Task<IReadOnlyList<object>>> read, T initial, bool many) =>
        new(changes, async () => (T)ToAnswer(await read(), many), initial);

    object ToAnswer(IReadOnlyList<object> rows, bool many)
    {
        if (!many) return rows.Count > 0 ? rows[0] : null!;
        var typed = Array.CreateInstance(ReadModelType, rows.Count);
        for (var index = 0; index < rows.Count; index++) typed.SetValue(rows[index], index);
        return typed;
    }

    async Task<SemanticGraphAccess> Decide(QueryContext context, SemanticCaller caller, SemanticGraphFoldRequest? rows = null)
    {
        if (_query.Authorization is null) return new SemanticGraphAccess.Allowed();
        if (!ReadsRecordedState || _runtime is not ISemanticGraphAccess access) return DecideWithoutState(context, caller);

        return await RowsShareTheRecordedNamespace()
            ? await access.Decide(_query, caller, PolicyArguments(context), rows)
            : DecideWithoutState(context, caller);
    }

    SemanticGraphAccess DecideWithoutState(QueryContext context, SemanticCaller caller) =>
        SemanticRecordedStatePolicies.DecideWithoutState(_query, _runtime.Plan, caller, PolicyArguments(context));

    // The recorded state is the host namespace's, so it says nothing about rows of another one. A session connects first when it runs something.
    async Task<bool> RowsShareTheRecordedNamespace()
    {
        if (_sessions is null) return true;
        await using var session = _sessions.Open(Neo4jAccessMode.Read);
        return IsInHostNamespace(session);
    }

    SemanticGraphAccess.Allowed Allowed(SemanticGraphAccess access, HttpContext? http) => access switch
    {
        SemanticGraphAccess.Allowed allowed => allowed,
        SemanticGraphAccess.Undecided undecided => throw SemanticUnsupportedQueries.Refuse(
            _query.Id?.ToString() ?? _query.Name,
            nameof(SemanticExecutionCapability.Authorization),
            undecided.Details,
            http),
        _ => throw new SemanticQueryRejected(SemanticRecordedStatePolicies.DeniedReason)
    };

    // An argument the caller leaves out stays out, so a policy that compares with it denies.
    Dictionary<string, SemanticValue> PolicyArguments(QueryContext context)
    {
        var arguments = new Dictionary<string, SemanticValue>(StringComparer.Ordinal);
        foreach (var argument in _query.Arguments)
        {
            if (context.Arguments?.TryGetValue(argument.Name, out var value) == true && value is not null)
            {
                arguments[argument.Name] = SemanticQueryKeys.From(value.ToString(), argument.Type, _runtime.Plan.Model.Application);
            }
        }

        return arguments;
    }

    SemanticCaller Caller() => SemanticCallers.From(_context.HttpContext?.User ?? new ClaimsPrincipal());

    // Every answer is authorized here, the later ones of a live query too, so a caller the state stops allowing gets no further rows.
    async Task<IReadOnlyList<object>> Read(QueryContext context, SemanticCaller caller, HttpContext? http)
    {
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var argument in _query.Arguments)
        {
            if (context.Arguments?.TryGetValue(argument.Name, out var value) == true && value is not null) arguments[argument.Name] = value.ToString();
        }

        if (_sessions is null)
        {
            var request = FoldRequest(arguments);
            var access = Allowed(await Decide(context, caller, request), http);
            return FoldRows(ReadsRecordedState && _runtime is ISemanticGraphAccess ? access.Rows : await _graphs!.Query(request.Query, request.Arguments), http);
        }

        Allowed(await Decide(context, caller), http);
        var rows = await ReadFromSession(_sessions, context, caller, arguments, http);

        // The rows were read after the decision, so they are given out only when the state still allows the caller.
        if (ReadsRecordedState) Allowed(await Decide(context, caller), http);
        return rows;
    }

    async Task<IReadOnlyList<object>> ReadFromSession(
        IGraphSessionFactory sessions,
        QueryContext context,
        SemanticCaller caller,
        Dictionary<string, object?> arguments,
        HttpContext? http)
    {
        await using var session = sessions.Open(Neo4jAccessMode.Read);
        if (ReadsRecordedState && !IsInHostNamespace(session)) Allowed(DecideWithoutState(context, caller), http);
        if (SemanticGraphViews.Collects(_query))
        {
            return await new SemanticGraphViewReader(_runtime.Plan.Model.Application, _query, _model, ReadModelType).Read(session, arguments, context.CancellationToken);
        }

        var cypher = SemanticGraphCypher.Lower(_query, _graph, arguments, session.DatabaseMode);
        var rows = new List<object>();
        var cursor = await session.Run(cypher.Text, cypher.Parameters);
        await foreach (var record in cursor.WithCancellation(context.CancellationToken))
        {
            rows.Add(Row(record, cypher.Columns));
        }

        return rows;
    }

    // Without a configured Neo4j the sandbox answers over its own fold of the committed facts. As in the Cypher lowering, an omitted
    // argument leaves its condition out.
    SemanticGraphFoldRequest FoldRequest(Dictionary<string, object?> arguments)
    {
        var supplied = arguments.ToDictionary(argument => argument.Key, argument => argument.Value?.ToString(), StringComparer.Ordinal);
        return new(_query with { Conditions = [.. _query.Conditions.Where(condition => condition.Argument is null || supplied.ContainsKey(condition.Argument))] }, supplied);
    }

    IReadOnlyList<object> FoldRows(IReadOnlyList<Dictionary<string, SemanticValue>>? rows, HttpContext? http) =>
        [.. (rows ?? throw SemanticUnsupportedQueries.Refuse(
            _query.Id?.ToString() ?? _query.Name,
            "World",
            "The sandbox world could not be read to answer the graph query.",
            http)).Select(FoldRow)];

    DynamicReadModel FoldRow(Dictionary<string, SemanticValue> values)
    {
        var row = (DynamicReadModel)JsonSerializer.Deserialize("{}", ReadModelType)!;
        var key = new List<string>();
        foreach (var property in _model.Properties.Where(candidate => values.ContainsKey(candidate.Name)))
        {
            var value = SemanticJsonValues.ToObject(values[property.Name], property.Type, _runtime.Plan.Model.Application);
            row.Values[property.Name] = JsonSerializer.SerializeToElement(value);
            if (property.IsIdentifier) key.Add(value?.ToString() ?? string.Empty);
        }

        return JsonSerializer.Deserialize(JsonSerializer.Serialize(new { Id = string.Join('|', key) }), ReadModelType) is DynamicReadModel withId
            ? SemanticGraphRows.Merge(withId, row)
            : row;
    }

    DynamicReadModel Row(IRecord record, IReadOnlyList<SemanticGraphColumn> columns)
    {
        var row = (DynamicReadModel)JsonSerializer.Deserialize("{}", ReadModelType)!;
        var identifiers = _model.Properties.Where(property => property.IsIdentifier).ToArray();
        var key = new List<string>();
        foreach (var column in columns)
        {
            var property = _model.Properties.Single(candidate => candidate.Id == column.Property);
            var value = record[column.Name];
            row.Values[property.Name] = JsonSerializer.SerializeToElement(value);
            if (property.IsIdentifier) key.Add(value?.ToString() ?? string.Empty);
        }

        return JsonSerializer.Deserialize(JsonSerializer.Serialize(new { Id = string.Join('|', key) }), ReadModelType) is DynamicReadModel withId
            ? SemanticGraphRows.Merge(withId, row)
            : row;
    }
}
