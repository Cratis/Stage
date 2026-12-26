// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.given;

public class a_registration_history : Specification
{
    protected const string First = "first";
    protected const string Second = "second";

    protected static AppendedEventResponse Registered(string id, string name, int number = 1) => Stored("Registered", id, new { name, number });

    protected static AppendedEventResponse Imported(string id, string label) => Stored("Imported", id, new { label });

    protected static AppendedEventResponse Withdrawn(string id) => Stored("Withdrawn", id, new { });

    /// <summary>Compiles registrations guarded by one constraint, named OnlyOnce.</summary>
    /// <param name="rules">The lines of the constraint.</param>
    /// <returns>The execution plan.</returns>
    protected static SemanticExecutionPlan Plan(params string[] rules) => compiled_plan.From($$"""
        module Records
          feature Registration
            slice StateChange Register
              command Register
                id String identifier
                name String
                number Int
                produces Registered
                  for id
                  name = name
                  number = number
              command Import
                id String identifier
                label String
                produces Imported
                  for id
                  label = label
              command Withdraw
                id String identifier
                produces Withdrawn
                  for id
              event Registered
                name String
                number Int
              event Imported
                label String
              event Withdrawn
              constraint OnlyOnce
                {{string.Join("\n        ", rules)}}
        """);

    internal static SemanticWorld Rebuild(SemanticExecutionPlan plan, params AppendedEventResponse[] history)
    {
        foreach (var (sequenceNumber, stored) in history.Index())
        {
            stored.Context.SequenceNumber = (ulong)sequenceNumber;
        }

        return SemanticWorldRebuilder.Create(plan, history, (ulong)history.Length - 1, evidence: exact_storage.Of(plan));
    }

    protected static void ShouldAccept(SemanticExecutionPlan plan, params AppendedEventResponse[] history) =>
        Rebuild(plan, history).Facts.Length.ShouldEqual(history.Length);

    protected static void ShouldRefuse(SemanticExecutionPlan plan, params AppendedEventResponse[] history)
    {
        var error = Catch.Exception(() => Rebuild(plan, history));
        error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
        error.Message.ShouldContain("violate constraint 'OnlyOnce'");
    }

    static AppendedEventResponse Stored(string eventType, string id, object content) => new()
    {
        Content = JsonSerializer.Serialize(content),
        Context = new Cratis.Chronicle.Contracts.Sequences.EventContext
        {
            EventType = new Cratis.Chronicle.Contracts.Sequences.EventType { Id = eventType, Generation = 1 },
            EventSourceId = id,
            EventSourceType = "Default",
            EventStreamType = "All",
            EventStreamId = "Default",
            Occurred = new() { Value = "2026-09-24T12:00:00.0000000+00:00" }
        }
    };
}
