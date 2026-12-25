// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json;
using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Cratis.Stage.Semantics;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.given;

public class a_runtime_with_personal_data : Specification
{
    const string Source = """
        concept PersonalName : String pii
        policy IsNamed
          reads Summary as summary by recordId
          require summary.name == $identity.id
        module Records
          feature Registration
            slice StateChange Register
              command Register
                recordId String identifier
                name PersonalName
                label String
                produces Registered
                  for recordId
                  name = name
                  label = label
              event Registered
                name PersonalName
                label String
            slice StateChange Confirm
              command Confirm
                recordId String identifier
                note String
                authorize IsNamed
                produces Confirmed
                  for recordId
                  note = note
              event Confirmed
                note String
            slice StateView Summaries
              readmodel Summary
                recordId String key
                name PersonalName
                label String
              projection SummaryProjection => Summary
                from Registered
                  recordId = $eventSourceId
                  name = name
                  label = label
              query AllSummaries => observable Summary[]
            slice StateView People
              graph People
                node Person
                  recordId String key
                  name PersonalName
              projection PeopleGraph => graph People
                node Person
                  from Registered key $eventSourceId
                    recordId = $eventSourceId
                    name = name
              readmodel PersonRow
                recordId String key
                name PersonalName
              query PersonById => PersonRow[] graph People
                by recordId String
                match person:Person
                where person.recordId = $recordId
                return
                  recordId = person.recordId
                  name = person.name
        """;

    protected static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    private protected a_semantic_fact_log _log = null!;
    private protected a_personal_fact_reader _reader = null!;
    private protected a_comparison_clock _clock = null!;
    private protected SemanticRuntime _runtime = null!;

    protected string? Fault => _runtime.FaultReason;

    async Task Establish()
    {
        _log = new();
        _reader = new(_log);
        _clock = new();
        _runtime = new(compiled_plan.From(Source), _log, SemanticWorld.Empty) { FactReader = _log, PersonalFacts = _reader, ComparisonTime = _clock };
        Assert.IsType<SemanticAccepted>(await Execute("Register", new(), false, ("recordId", "first"), ("name", "alice"), ("label", "one")));
        Assert.IsType<SemanticAccepted>(await Execute("Register", new(), false, ("recordId", "second"), ("name", "bob"), ("label", "two")));

        // The session compares while it answers, so each specification starts at the beginning of an interval.
        Assert.Equal("first:alice:one,second:bob:two", await Summaries());
    }

    protected static ClaimsPrincipal Caller(string id) => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "fixture"));

    // What the event log returns for a stored event, without a new event.
    protected void Store(int position, string name)
    {
        var fact = _log.Facts[position];
        var property = _runtime.Plan.Events[fact.EventContract].Properties.Single(candidate => candidate.Name == "name").Id;
        _log.Facts[position] = fact with
        {
            Values = [.. fact.Values.Select(value => value.TargetProperty == property ? new SemanticPropertyValue(property, SemanticValue.Text(name)) : value)]
        };
    }

    protected void RefuseReads() => _reader.Answer = Task.FromException<ImmutableArray<SemanticFact>>(new SemanticFactReadFailed(new IOException("Event log unavailable.")));

    protected Task<SemanticExecutionResult> Execute(string command, ClaimsPrincipal caller, bool validateOnly, params (string Name, string Value)[] values) => _runtime.Execute(
        _runtime.Plan.Commands.Values.Single(candidate => candidate.Name == command),
        values.ToDictionary(value => value.Name, value => JsonSerializer.SerializeToElement(value.Value)),
        caller,
        new(DateTimeOffset.UnixEpoch, "subject", "name", "user"),
        validateOnly);

    protected async Task<string> Summaries()
    {
        var model = _runtime.Plan.ReadModels.Values.Single(candidate => candidate.Name == "Summary");
        var instances = await _runtime.ReadModels(model.Id);
        return string.Join(',', instances.Select(instance => string.Join(':', model.Properties.Select(property => ((SemanticTextValue)instance.Values.Single(value => value.TargetProperty == property.Id).Value).Value))));
    }

    protected async Task<object?> Perform(string query, QueryArguments? arguments = null)
    {
        var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var provider = new SemanticRuntimeQueryPerformerProvider([_runtime], [new DynamicTypeFactory()], [http]);
        var performer = provider.Performers.Single(candidate => candidate.Name == query);
        return await performer.Perform(new(performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, arguments ?? []));
    }

    protected static string Names(IEnumerable<object> rows) => string.Join(',', rows.Cast<DynamicReadModel>().Select(row => row.Values["name"].GetString()));

    void Destroy() => _runtime.Dispose();
}
