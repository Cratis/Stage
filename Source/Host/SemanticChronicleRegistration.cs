// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.Connections;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.Commands;
using Cratis.Chronicle.Contracts.EventStores;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.EventSequences;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Runtime;
using Cratis.Stage.Semantics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ChronicleEvents = Cratis.Chronicle.Contracts.Events;
using ChronicleEventSources = Cratis.Chronicle.Contracts.EventSources;
using ChronicleEventTypes = Cratis.Chronicle.Contracts.EventTypes;
using ChronicleExternalServices = Cratis.Chronicle.Contracts.ExternalServices;
using ChronicleProjections = Cratis.Chronicle.Contracts.Projections;
using ChronicleReadModels = Cratis.Chronicle.Contracts.ReadModels;
using ChronicleSequences = Cratis.Chronicle.Contracts.Sequences;

namespace Cratis.Stage.Host;

internal static class SemanticChronicleRegistration
{
    internal const string SeedSubject = "stage-seed";

    /// <summary>The environment variable naming the graph sink type the kernel projects graphs to; Neo4j when unset, InMemoryGraph for a kernel with no Neo4j.</summary>
    internal const string GraphSinkVariable = "Stage__Graph__SinkType";

    /// <summary>The prefix of the variable naming the base URL of an external service the model's sinks store read models in: <c language="text">Stage__ExternalServices__&lt;Name&gt;__BaseUrl</c>.</summary>
    internal const string ExternalServiceUrlVariablePrefix = "Stage__ExternalServices__";

    /// <summary>The base URL an external service has until the deployment configures its own.</summary>
    internal const string DevelopmentExternalServiceUrl = "http://localhost:9000";

    /// <summary>The kernel refused the external services or the read models stored in them, which then stay in process.</summary>
    internal const string ExternalSinkRefused = "STAGE-SINK-001";

    /// <summary>A read model stored in an external service is held in process, because the kernel cannot write it exactly.</summary>
    internal const string ExternalSinkInProcess = "STAGE-SINK-002";

    internal static bool IsEmpty(ulong tail) => tail == ulong.MaxValue;

    internal static Task<SemanticWorld> Register(IChronicleClient client, string name, SemanticExecutionPlan plan) => Register(client, name, plan, SemanticSeedPlan.Empty);

    /// <summary>
    /// Registers the model's contracts with Chronicle, seeds the event sources that have no events yet, and reconstructs the world from the log.
    /// </summary>
    /// <param name="client">The Chronicle client.</param>
    /// <param name="name">The event store name.</param>
    /// <param name="plan">The execution plan.</param>
    /// <param name="seeds">The events the model's seed blocks start the application with.</param>
    /// <returns>The world the log holds, seeds included.</returns>
    internal static Task<SemanticWorld> Register(IChronicleClient client, string name, SemanticExecutionPlan plan, SemanticSeedPlan seeds) =>
        Register(client, name, new SemanticReplayPlan(plan), seeds);

    /// <summary>
    /// Registers the model's contracts with Chronicle, seeds the event sources that have no events yet, and reconstructs the world from the log through the replay plan.
    /// </summary>
    /// <param name="client">The Chronicle client.</param>
    /// <param name="name">The event store name.</param>
    /// <param name="replay">The execution plan and the body execution reducer transitions replay through, if any.</param>
    /// <param name="seeds">The events the model's seed blocks start the application with.</param>
    /// <param name="graphSinks">The named sink each graph that chooses one stores to, by graph name; omitted, every graph stores to the kernel's default graph sink.</param>
    /// <returns>The world the log holds, seeds included.</returns>
    /// <param name="notes">Where the warnings about event types a restart will refuse are added; omitted, they are dropped.</param>
    /// <param name="seedLogger">The logger for the startup seed appender and publication relay.</param>
    /// <param name="externalSinks">The external services, and the read models stored in them, the kernel writes; omitted, every read model stays in process.</param>
    internal static async Task<SemanticWorld> Register(IChronicleClient client, string name, SemanticReplayPlan replay, SemanticSeedPlan seeds, IReadOnlyDictionary<string, string>? graphSinks = null, List<SemanticModelLoadDiagnostic>? notes = null, ILogger<SemanticFactAppender>? seedLogger = null, ExternalSinkMirrors? externalSinks = null) =>
        (await RegisterAndRebuild(client, name, replay, seeds, graphSinks, notes, seedLogger, externalSinks)).World;

    /// <summary>
    /// Registers the model's contracts with Chronicle, seeds the event sources that have no events yet, and reconstructs the world together with the record tail of the log.
    /// </summary>
    /// <param name="client">The Chronicle client.</param>
    /// <param name="name">The event store name.</param>
    /// <param name="replay">The execution plan and the body execution reducer transitions replay through, if any.</param>
    /// <param name="seeds">The events the model's seed blocks start the application with.</param>
    /// <param name="graphSinks">The named sink each graph that chooses one stores to, by graph name; omitted, every graph stores to the kernel's default graph sink.</param>
    /// <param name="notes">Where the warnings about event types a restart will refuse, and about recorded dispatch intents, are added; omitted, they are dropped.</param>
    /// <param name="seedLogger">The logger for the startup seed appender and publication relay.</param>
    /// <param name="externalSinks">The external services, and the read models stored in them, the kernel writes; omitted, every read model stays in process.</param>
    /// <returns>The world the log holds, seeds included, and the log's record tail.</returns>
    internal static async Task<SemanticRebuiltWorld> RegisterAndRebuild(IChronicleClient client, string name, SemanticReplayPlan replay, SemanticSeedPlan seeds, IReadOnlyDictionary<string, string>? graphSinks = null, List<SemanticModelLoadDiagnostic>? notes = null, ILogger<SemanticFactAppender>? seedLogger = null, ExternalSinkMirrors? externalSinks = null)
    {
        var plan = replay.Plan;
        var store = await client.GetEventStore(name);
        await store.Connection.Connect();
        var accessor = (IChronicleServicesAccessor)store.Connection;

        // The shape each event type is registered with follows what the kernel already holds for it, decided once so a reconnect re-registers the same shapes.
        var known = await SemanticStoredSchemas.Read(accessor, name, plan);
        notes?.AddRange(SemanticStoredSchemas.Warnings(plan, known));
        var registrations = plan.Events.Values.Select(@event =>
        {
            var schema = SemanticStoredSchemas.Schema(@event, plan.Model.Application, known[SemanticStoredEventNames.Of(@event)]);
            return new ChronicleEvents.EventTypeRegistration
            {
                Type = new ChronicleEvents.EventType { Id = SemanticStoredEventNames.Of(@event), Generation = 1 },
                Schema = schema,
                Owner = ChronicleEvents.EventTypeOwner.Client,
                Source = ChronicleEvents.EventTypeSource.Code,
                Visibility = SemanticPublicEvents.IsPublished(@event) ? ChronicleEvents.EventTypeVisibility.Public : ChronicleEvents.EventTypeVisibility.Private,
                EventStore = SemanticPublicEvents.IsForeign(@event) ? @event.Origin! : string.Empty,
                Generations = [new ChronicleEvents.EventTypeGenerationDefinition { Generation = 1, Schema = schema }]
            };
        }).ToArray();

        var sources = (plan.Model.Application.EventSources.IsDefault ? [] : plan.Model.Application.EventSources)
            .Select(source => new ChronicleEventSources.EventSourceDefinition
            {
                Name = source.SourceKind,
                Owner = ChronicleEventSources.EventSourceOwner.Client,
                Concurrency = ChronicleEventSources.ConcurrencyDimensions.None,
                Streams = [.. source.Streams.Select(stream => new ChronicleEventSources.EventStreamDefinition
                {
                    Name = stream.StreamKind,
                    Concurrency = ChronicleEventSources.ConcurrencyDimensions.None
                })]
            }).ToArray();

        // A graph is projected only by the kernel's graph sink, so its read model and projection are registered with the kernel
        // the same way whether the kernel is the embedded one or an external Chronicle.
        // The sink type stays the deployment's choice; a graph that names a sink carries that name, and the kernel maps it to storage.
        var graphs = SemanticGraphMirrors.Lower(plan, Environment.GetEnvironmentVariable(GraphSinkVariable) is { Length: > 0 } sink ? sink : SemanticGraphMirrors.Neo4jSinkTypeId, graphSinks);

        foreach (var left in externalSinks?.NotMirrored ?? [])
        {
            notes?.Add(new(ExternalSinkInProcess, $"Read model '{left.ReadModel}' is stored in an external service, but the kernel does not write it: {left.Reason}") { Severity = DiagnosticSeverity.Warning });
        }

        var externalSinksReported = false;

        // Only register contracts on reconnect: the published semantic world must not be rebuilt or replaced.
        store.Connection.Lifecycle.OnConnected += RegisterContracts;
        await RegisterContracts();

        // Never trust what was sent: exactness is decided from the schema the kernel now holds.
        var storedSchemas = await SemanticStoredSchemas.Read(accessor, name, plan);
        var evidence = SemanticStorageEvidence.FromStoredSchemas(storedSchemas, seeds);
        var tail = await Tail();
        var publicationLogger = seedLogger ?? NullLogger<SemanticFactAppender>.Instance;
        if (!seeds.IsEmpty)
        {
            var appender = new SemanticFactAppender(client, new StageEventStoreName(store.Name), plan, publicationLogger);
            var (logged, seededTail, appendedSeed, lostRace) = await Seed(appender, store.Connection, store.Name, replay, seeds, (tail, evidence));
            if (logged.Count > 0 && IsEmpty(tail) && !lostRace)
            {
                // The host appended these events itself, moments ago, and holds them in memory: the world is theirs, not read back through storage.
                return new(SemanticWorldRebuilder.Create(replay, logged, seededTail, exact: false), seededTail);
            }

            if (appendedSeed || lostRace)
            {
                tail = await Tail();
            }
        }

        if (IsEmpty(tail))
        {
            return new(SemanticWorld.Empty, ulong.MaxValue);
        }

        var history = await ReadHistory(accessor, store.Name, tail);
        await SemanticPublicationRelay.Replay(store.Connection, store.Name, history, publicationLogger);

        // Readers only: recorded intents are reported, never dispatched.
        var intents = SemanticDispatchIntents.Scan(history);
        notes?.AddRange(intents.Diagnostics);
        if (notes is not null && !intents.Committed.IsEmpty)
        {
            notes.Add(new(SemanticDispatchIntents.NotDispatched, $"{intents.Committed.Length} recorded ability dispatch intents are not dispatched by this Stage version; they stay recorded for a version that does.") { Severity = DiagnosticSeverity.Warning });
        }

        return new(SemanticWorldRebuilder.Create(replay, history, tail, evidence: evidence), tail);

        async Task<ulong> Tail() => (await accessor.Services.Sequences.TailSequenceNumber(new ChronicleSequences.TailSequenceNumberRequest
        {
            EventStore = store.Name,
            Namespace = EventStoreNamespaceName.Default,
            EventSequenceId = EventSequenceId.Log
        })).EnsureSuccess().SequenceNumber;

        // The kernel refuses a read model whose external service is not registered, so the services go first. A kernel that cannot
        // store in an external service must not stop the sandbox: the read models stay in process and the refusal is reported once.
        async Task RegisterExternalSinks(IChronicleServicesAccessor connectedAccessor)
        {
            try
            {
                (await connectedAccessor.Services.ExternalServices.AddExternalServices(new ChronicleExternalServices.AddExternalServicesRequest
                {
                    EventStore = store.Name,
                    ExternalServices = [.. externalSinks!.Services]
                })).EnsureSuccess();
                if (externalSinks.Mirrors.Count > 0)
                {
                    await connectedAccessor.Services.ReadModels.RegisterMany(new ChronicleReadModels.RegisterManyRequest
                    {
                        EventStore = store.Name,
                        Owner = ChronicleReadModels.ReadModelOwner.Client,
                        ReadModels = [.. externalSinks.Mirrors.Select(mirror => mirror.ReadModel)],
                        Source = ChronicleReadModels.ReadModelSource.User
                    });
                    await connectedAccessor.Services.Projections.Register(new ChronicleProjections.RegisterRequest
                    {
                        EventStore = store.Name,
                        Owner = ChronicleProjections.ProjectionOwner.Client,
                        Projections = [.. externalSinks.Mirrors.Select(mirror => mirror.Projection)]
                    });
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                if (!externalSinksReported)
                {
                    externalSinksReported = true;
                    notes?.Add(new(ExternalSinkRefused, $"The kernel did not accept the external services or the read models stored in them, so those read models stay in process: {exception.Message}") { Severity = DiagnosticSeverity.Warning });
                }
            }
        }

        async Task RegisterContracts()
        {
            var connectedAccessor = (IChronicleServicesAccessor)store.Connection;
            (await connectedAccessor.Services.EventStores.EnsureEventStore(new EnsureEventStoreRequest { Name = store.Name })).EnsureSuccess();
            if (registrations.Length > 0)
            {
                (await connectedAccessor.Services.EventTypes.RegisterEventTypes(new ChronicleEventTypes.RegisterEventTypesRequest
                {
                    EventStore = store.Name,
                    Types = registrations
                })).EnsureSuccess();
            }
            if (graphs.Count > 0)
            {
                await connectedAccessor.Services.ReadModels.RegisterMany(new ChronicleReadModels.RegisterManyRequest
                {
                    EventStore = store.Name,
                    Owner = ChronicleReadModels.ReadModelOwner.Client,
                    ReadModels = [.. graphs.Select(graph => graph.ReadModel)],
                    Source = ChronicleReadModels.ReadModelSource.User
                });
                await connectedAccessor.Services.Projections.Register(new ChronicleProjections.RegisterRequest
                {
                    EventStore = store.Name,
                    Owner = ChronicleProjections.ProjectionOwner.Client,
                    Projections = [.. graphs.Select(graph => graph.Projection)]
                });
            }
            if (externalSinks is { IsEmpty: false })
            {
                await RegisterExternalSinks(connectedAccessor);
            }
            if (sources.Length > 0)
            {
                (await connectedAccessor.Services.EventSources.RegisterEventSources(new ChronicleEventSources.RegisterEventSourcesRequest
                {
                    EventStore = store.Name,
                    Sources = sources
                })).EnsureSuccess();
            }
        }
    }

    /// <summary>
    /// Gets the base URL of an external service from the environment, by the name of the service.
    /// </summary>
    /// <param name="service">The name of the service.</param>
    /// <returns>The configured base URL, or the development placeholder when none is configured.</returns>
    internal static string ExternalServiceUrl(string service) =>
        Environment.GetEnvironmentVariable($"{ExternalServiceUrlVariablePrefix}{service}__BaseUrl") is { Length: > 0 } url ? url : DevelopmentExternalServiceUrl;

    internal static Task<SemanticWorld> Rebuild(IChronicleServicesAccessor accessor, string name, SemanticExecutionPlan plan, ulong tail) =>
        Rebuild(accessor, name, new SemanticReplayPlan(plan), tail);

    internal static async Task<SemanticWorld> Rebuild(IChronicleServicesAccessor accessor, string name, SemanticReplayPlan replay, ulong tail, SemanticStorageEvidence? evidence = null) =>
        SemanticWorldRebuilder.Create(replay, await ReadHistory(accessor, name, tail), tail, evidence: evidence);

    static async Task<ChronicleSequences.AppendedEventResponse[]> ReadHistory(IChronicleServicesAccessor accessor, string name, ulong tail)
    {
        var events = (await accessor.Services.Sequences.FromSequenceNumber(new ChronicleSequences.FromSequenceNumberRequest
        {
            EventStore = name,
            Namespace = EventStoreNamespaceName.Default,
            EventSequenceId = EventSequenceId.Log,
            FromEventSequenceNumber = 0
        })).EnsureSuccess().ToArray();
        var after = (await accessor.Services.Sequences.TailSequenceNumber(new ChronicleSequences.TailSequenceNumberRequest
        {
            EventStore = name,
            Namespace = EventStoreNamespaceName.Default,
            EventSequenceId = EventSequenceId.Log
        })).EnsureSuccess().SequenceNumber;
        if (after != tail)
        {
            throw new SemanticWorldRebuildRefused("The Chronicle event-log tail changed during world reconstruction.");
        }

        return events;
    }

    // Each event source is seeded once. Validate the proposed history against the same tail that guards the append.
    static async Task<(IReadOnlyList<ChronicleSequences.AppendedEventResponse> Logged, ulong Tail, bool AppendedSeed, bool LostRace)> Seed(SemanticFactAppender appender, IChronicleConnection connection, string name, SemanticReplayPlan replay, SemanticSeedPlan seeds, (ulong Tail, SemanticStorageEvidence Evidence) snapshot)
    {
        var accessor = (IChronicleServicesAccessor)connection;
        var appended = new List<ChronicleSequences.AppendedEventResponse>();
        var tail = snapshot.Tail;
        var history = await HistoryAtTail();
        var appendedSeed = false;
        var lostRace = false;
        foreach (var group in seeds.Groups)
        {
            if (InHistory(group.EventSourceId) || await SemanticFactAppender.HasCompletedSeed(connection, name, group.EventSourceId))
            {
                continue;
            }

            var logged = group.Facts.Where(fact =>
                !SemanticPublicEvents.IsPublished(replay.Plan.Events[fact.EventContract]) && !SemanticPublicEvents.IsForeign(replay.Plan.Events[fact.EventContract]));
            var first = IsEmpty(tail) ? 0 : tail + 1;
            var proposed = SemanticSeeds.Stored(replay.Plan, logged, first, seeds.Occurred).ToArray();
            var trial = history.Concat(proposed).ToArray();
            var nextTail = proposed.Length == 0 ? tail : proposed[^1].Context.SequenceNumber;
            if (!IsEmpty(nextTail))
            {
                SemanticWorldRebuilder.Create(replay, trial, nextTail, exact: !IsEmpty(snapshot.Tail) || lostRace, evidence: snapshot.Evidence);
            }

            try
            {
                if (await appender.AppendSeeds(group.EventSourceId, group.Facts, SemanticSeeds.Occurrence(seeds.Occurred), tail))
                {
                    tail = nextTail;
                    history = trial;
                    appended.AddRange(proposed);
                    appendedSeed = true;
                }
            }
            catch (SemanticFactTailChanged)
            {
                // If the source was filled, it no longer needs seeding. Otherwise fail closed rather than append against stale history.
                lostRace = true;
                tail = await appender.Tail();
                history = await HistoryAtTail();
                if (!InHistory(group.EventSourceId))
                {
                    throw new SemanticWorldRebuildRefused("The Chronicle event-log tail changed during world reconstruction.");
                }
            }
        }

        return (appended, tail, appendedSeed, lostRace);

        bool InHistory(string source) => history.Any(@event => HostExtensionEvents.IsFact(replay.Plan, @event.Context.EventType) && @event.Context.EventSourceId == source);

        async Task<ChronicleSequences.AppendedEventResponse[]> HistoryAtTail() => IsEmpty(tail) ? [] : await ReadHistory(accessor, name, tail);
    }
}
