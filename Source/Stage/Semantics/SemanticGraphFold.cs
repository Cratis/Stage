// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Semantics;

// Folds committed facts through the graph projections of a model into an in-memory property graph. It is the same fold
// Screenplay's reference graph runner applies, owned here so the sandbox reads a graph back and decides graph specifications
// with one implementation. Graph queries are evaluated over it by SemanticGraphQueries.
public static class SemanticGraphFold
{
    public const string DefaultClock = "2000-01-01T00:00:00.0000000Z";

    public static ImmutableArray<string> Decide(SemanticApplication application, SemanticGraphSpecification specification) =>
        Decide(application, specification, LanguageVersion.V83, SemanticVersion.V83);

    public static ImmutableArray<string> Decide(ExecutableSemanticModel model, SemanticGraphSpecification specification) =>
        Decide(model.Application, specification, model.LanguageVersion, model.SemanticVersion);

    public static SemanticGraphState Fold(SemanticApplication application, IEnumerable<SemanticFact> facts)
    {
        var state = new SemanticGraphState(application);
        foreach (var fact in facts)
        {
            var @event = new SemanticSpecificationEvent(fact.EventContract, fact.Values) { EventSource = fact.Context?.EventSource };
            state.Apply(@event, fact.Occurred?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) ?? DefaultClock);
        }

        return state;
    }

    public static SemanticGraphReadBack? Project(SemanticApplication application, string graph, IEnumerable<SemanticFact> facts)
    {
        if (application.Graphs.IsDefault || application.Graphs.All(candidate => candidate.Name != graph)) return null;

        return Fold(application, facts).ReadBack(graph);
    }

    internal static ImmutableArray<string> Decide(SemanticApplication application, SemanticGraphSpecification specification, LanguageVersion languageVersion, SemanticVersion semanticVersion)
    {
        var state = new SemanticGraphState(application);
        foreach (var step in specification.GivenGraphs) state.Seed(step);
        foreach (var @event in specification.Given.Concat(specification.WhenAppended is null ? [] : [specification.WhenAppended]))
        {
            state.Apply(@event, specification.Clock ?? DefaultClock);
        }

        var failures = ImmutableArray.CreateBuilder<string>();
        foreach (var step in specification.ThenGraphs)
        {
            foreach (var element in step.Elements) state.Assert(step.Graph, element, failures);
        }

        var readModels = SemanticGraphQueries.ReadModels(application);
        var authorization = new SemanticGraphSpecificationAuthorization(application, specification, languageVersion, semanticVersion);
        foreach (var expectation in specification.ThenQueries)
        {
            if (authorization.ShouldAssert(expectation, failures)) SemanticGraphQueries.Assert(application, readModels, state, expectation, failures);
        }

        return failures.ToImmutable();
    }

    internal static string? Canon(SemanticValue? value) => value switch
    {
        null => null,
        SemanticTextValue text => Guid.TryParse(text.Value, out var guid) ? guid.ToString("D", CultureInfo.InvariantCulture) : text.Value,
        SemanticNumberValue number => number.Value.ToString("G29", CultureInfo.InvariantCulture),
        SemanticBooleanValue boolean => boolean.Value ? "true" : "false",
        SemanticNullValue => "null",
        SemanticArrayValue array => $"[{string.Join(", ", array.Values.Select(Canon))}]",
        _ => value.ToString()
    };
}

public sealed class SemanticGraphState(SemanticApplication application)
{
    readonly Dictionary<string, SemanticGraph> _graphs = application.Graphs.IsDefault ? [] : application.Graphs.ToDictionary(graph => graph.Name, StringComparer.Ordinal);
    readonly Dictionary<(string Graph, string Label, string Key), Dictionary<string, SemanticValue>> _nodes = [];
    readonly Dictionary<(string Graph, string Type, string Source, string Target, string? Identity), Dictionary<string, SemanticValue>> _edges = [];

    public void Seed(SemanticGraphStep step)
    {
        foreach (var element in step.Elements)
        {
            if (element.IsNode)
            {
                var node = UpsertNode(step.Graph, element.Name, SemanticGraphFold.Canon(element.Key));
                foreach (var value in element.Values) node[value.Property] = value.Value;
            }
            else
            {
                var edge = UpsertEdge(step.Graph, element.Name, SemanticGraphFold.Canon(element.Key), SemanticGraphFold.Canon(element.Target), element.Identity is null ? null : SemanticGraphFold.Canon(element.Identity));
                foreach (var value in element.Values) edge[value.Property] = value.Value;
            }
        }
    }

    public void Apply(SemanticSpecificationEvent appended, string clock)
    {
        foreach (var projection in application.GraphProjections) Apply(_graphs[projection.Graph], projection, appended, clock);
    }

    public IEnumerable<(string Key, Dictionary<string, SemanticValue> Properties)> Nodes(string graph, string label) =>
        _nodes.Where(node => node.Key.Graph == graph && node.Key.Label == label).Select(node => (node.Key.Key, node.Value));

    public IEnumerable<(string Source, string Target, string? Identity, Dictionary<string, SemanticValue> Properties)> Edges(string graph, string type) =>
        _edges.Where(edge => edge.Key.Graph == graph && edge.Key.Type == type).Select(edge => (edge.Key.Source, edge.Key.Target, edge.Key.Identity, edge.Value));

    public void Assert(string graph, SemanticGraphElementStep element, ImmutableArray<string>.Builder failures)
    {
        var description = element.IsNode
            ? $"node {element.Name} {SemanticGraphFold.Canon(element.Key)}"
            : $"edge {element.Name} from {SemanticGraphFold.Canon(element.Key)} to {SemanticGraphFold.Canon(element.Target)}{(element.Identity is null ? string.Empty : $" identified by {SemanticGraphFold.Canon(element.Identity)}")}";
        var actual = element.IsNode
            ? Node(graph, element.Name, SemanticGraphFold.Canon(element.Key))
            : Edge(graph, element.Name, SemanticGraphFold.Canon(element.Key), SemanticGraphFold.Canon(element.Target), element.Identity is null ? null : SemanticGraphFold.Canon(element.Identity));
        if (element.Absent)
        {
            if (actual is not null) failures.Add($"Expected no {description}, but it exists.");
            return;
        }

        if (actual is null)
        {
            failures.Add($"Expected {description}, but it does not exist.");
            return;
        }

        foreach (var value in element.Values)
        {
            if (!actual.TryGetValue(value.Property, out var held)) failures.Add($"Expected {description} to have {value.Property} = {SemanticGraphFold.Canon(value.Value)}, but it holds no value.");
            else if (SemanticGraphFold.Canon(held) != SemanticGraphFold.Canon(value.Value)) failures.Add($"Expected {description} to have {value.Property} = {SemanticGraphFold.Canon(value.Value)}, but it holds {SemanticGraphFold.Canon(held)}.");
        }
    }

    internal SemanticGraphReadBack ReadBack(string graph) => new(
        graph,
        [.. _nodes.Where(node => node.Key.Graph == graph)
            .OrderBy(node => node.Key.Label, StringComparer.Ordinal).ThenBy(node => node.Key.Key, StringComparer.Ordinal)
            .Select(node => new SemanticGraphNodeReadBack(node.Key.Label, node.Key.Key, Sorted(node.Value)))],
        [.. _edges.Where(edge => edge.Key.Graph == graph)
            .OrderBy(edge => edge.Key.Type, StringComparer.Ordinal).ThenBy(edge => edge.Key.Source, StringComparer.Ordinal)
            .ThenBy(edge => edge.Key.Target, StringComparer.Ordinal).ThenBy(edge => edge.Key.Identity, StringComparer.Ordinal)
            .Select(edge => new SemanticGraphEdgeReadBack(edge.Key.Type, edge.Key.Source, edge.Key.Target, edge.Key.Identity, Sorted(edge.Value)))]);

    static ImmutableSortedDictionary<string, SemanticValue> Sorted(Dictionary<string, SemanticValue> properties) =>
        properties.ToImmutableSortedDictionary(StringComparer.Ordinal);

    static IEnumerable<SemanticSpecificationEvent> Occurrences(SemanticGraphHandler handler, SemanticSpecificationEvent appended)
    {
        if (handler.ForEach is not { } collection)
        {
            yield return appended;
            yield break;
        }

        if (appended.Values.FirstOrDefault(value => value.TargetProperty == collection)?.Value is not SemanticArrayValue items) yield break;
        foreach (var item in items.Values)
        {
            yield return appended with { Values = [.. appended.Values.Select(value => value.TargetProperty == collection ? value with { Value = item } : value)] };
        }
    }

    static void ApplyMappings(Dictionary<string, SemanticValue> properties, SemanticGraphHandler handler, SemanticSpecificationEvent @event, string clock)
    {
        foreach (var mapping in handler.Mappings)
        {
            var source = Evaluate(mapping.Source, @event, clock);
            var factor = mapping.Factor is null ? 1m : Number(Evaluate(mapping.Factor, @event, clock)) ?? 1m;
            var current = properties.TryGetValue(mapping.Property, out var existing) ? Number(existing) ?? 0m : 0m;
            switch (mapping.Operation)
            {
                case SemanticProjectionOperation.Set when source is not null and not SemanticNullValue:
                    properties[mapping.Property] = source;
                    break;
                case SemanticProjectionOperation.Set or SemanticProjectionOperation.Clear:
                    properties.Remove(mapping.Property);
                    break;
                case SemanticProjectionOperation.Increment:
                    properties[mapping.Property] = SemanticValue.Number(current + 1);
                    break;
                case SemanticProjectionOperation.Decrement:
                    properties[mapping.Property] = SemanticValue.Number(current - 1);
                    break;
                case SemanticProjectionOperation.Add when Number(source) is { } amount:
                    properties[mapping.Property] = SemanticValue.Number(current + (amount * factor));
                    break;
                case SemanticProjectionOperation.Subtract when Number(source) is { } amount:
                    properties[mapping.Property] = SemanticValue.Number(current - (amount * factor));
                    break;
            }
        }
    }

    static SemanticValue? Evaluate(SemanticProjectionValue? value, SemanticSpecificationEvent @event, string clock) => value switch
    {
        SemanticProjectionLiteral literal => literal.Value,
        SemanticProjectionEventSourceIdentity => @event.EventSource?.Value,
        SemanticProjectionEventProperty property => EventProperty(property.Path, @event),
        SemanticProjectionEventContextValue { Path: "occurred" } => SemanticValue.Text(clock),
        SemanticProjectionEventContextValue { Path: "eventSourceId" } => @event.EventSource?.Value,
        _ => null
    };

    static SemanticValue? EventProperty(ImmutableArray<SemanticId> path, SemanticSpecificationEvent @event)
    {
        if (path.IsDefaultOrEmpty) return null;
        var current = @event.Values.FirstOrDefault(value => value.TargetProperty == path[0])?.Value;
        foreach (var segment in path.Skip(1))
        {
            current = (current as SemanticCompositeValue)?.Properties.FirstOrDefault(value => value.TargetProperty == segment)?.Value;
        }

        return current;
    }

    static decimal? Number(SemanticValue? value) => value switch
    {
        SemanticNumberValue number => number.Value,
        SemanticTextValue text when decimal.TryParse(text.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => null
    };

    void Apply(SemanticGraph graph, SemanticGraphProjection projection, SemanticSpecificationEvent appended, string clock)
    {
        foreach (var node in projection.Nodes)
        {
            var declared = graph.Nodes.First(candidate => candidate.Label == node.Name);
            foreach (var handler in node.Handlers.Where(handler => handler.Event == appended.EventContract))
            {
                foreach (var @event in Occurrences(handler, appended))
                {
                    if (SemanticGraphFold.Canon(Evaluate(handler.Key, @event, clock)) is not { } key) continue;
                    if (handler.Removes)
                    {
                        DeleteNode(graph.Name, node.Name, key, handler.Detach);
                        continue;
                    }

                    var properties = UpsertNode(graph.Name, node.Name, key);
                    properties[declared.Properties.First(property => property.IsKey).Name] = Evaluate(handler.Key, @event, clock)!;
                    ApplyMappings(properties, handler, @event, clock);
                }
            }
        }

        foreach (var edge in projection.Edges)
        {
            foreach (var handler in edge.Handlers.Where(handler => handler.Event == appended.EventContract))
            {
                foreach (var @event in Occurrences(handler, appended))
                {
                    if (SemanticGraphFold.Canon(Evaluate(handler.Source, @event, clock)) is not { } source || SemanticGraphFold.Canon(Evaluate(handler.Target, @event, clock)) is not { } target) continue;
                    var identity = SemanticGraphFold.Canon(Evaluate(handler.Identity, @event, clock));
                    if (handler.Removes)
                    {
                        DeleteEdge(graph.Name, edge.Name, source, target, identity);
                        continue;
                    }

                    ApplyMappings(UpsertEdge(graph.Name, edge.Name, source, target, identity), handler, @event, clock);
                }
            }
        }
    }

    Dictionary<string, SemanticValue>? Node(string graph, string label, string? key) => key is not null && _nodes.TryGetValue((graph, label, key), out var node) ? node : null;

    Dictionary<string, SemanticValue>? Edge(string graph, string type, string? source, string? target, string? identity) =>
        source is not null && target is not null && _edges.TryGetValue((graph, type, source, target, identity), out var edge) ? edge : null;

    Dictionary<string, SemanticValue> UpsertNode(string graph, string label, string? key)
    {
        var identity = (graph, label, key!);
        if (!_nodes.TryGetValue(identity, out var node))
        {
            _nodes[identity] = node = [];
            if (key is not null && _graphs[graph].Nodes.First(candidate => candidate.Label == label).Properties.FirstOrDefault(property => property.IsKey) is { } keyProperty)
            {
                node[keyProperty.Name] = SemanticValue.Text(key);
            }
        }

        return node;
    }

    Dictionary<string, SemanticValue> UpsertEdge(string graph, string type, string? source, string? target, string? identity)
    {
        var declared = _graphs[graph].Edges.First(edge => edge.Type == type);
        UpsertNode(graph, declared.Source, source);
        UpsertNode(graph, declared.Target, target);
        var key = (graph, type, source!, target!, identity);
        if (!_edges.TryGetValue(key, out var edge)) _edges[key] = edge = [];
        return edge;
    }

    void DeleteNode(string graph, string label, string key, bool detach)
    {
        _nodes.Remove((graph, label, key));
        if (!detach) return;
        foreach (var edge in _edges.Keys.Where(candidate => candidate.Graph == graph).ToArray())
        {
            var declared = _graphs[graph].Edges.First(candidate => candidate.Type == edge.Type);
            if ((declared.Source == label && edge.Source == key) || (declared.Target == label && edge.Target == key)) _edges.Remove(edge);
        }
    }

    void DeleteEdge(string graph, string type, string source, string target, string? identity) => _edges.Remove((graph, type, source, target, identity));
}
