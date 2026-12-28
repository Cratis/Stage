// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.Connections;
using Cratis.Chronicle.Contracts;
using Cratis.Chronicle.Contracts.EventStores;
using Cratis.Chronicle.Contracts.EventTypes;
using Cratis.Chronicle.Contracts.Queries;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Semantics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

using CommandResult = Cratis.Chronicle.Contracts.Commands.CommandResult;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration.given;

/// <summary>
/// A kernel that records what is registered, for a model that stores a read model in an HTTP external service.
/// </summary>
public class an_external_sink_store : Specification
{
    protected const string Source = """
        service CustomersApi http
          allow writes
          operation PutCustomer upsert PUT    /customers/{key}
          operation DeleteCustomer remove DELETE /customers/{key}
          operation GetCustomer read   GET    /customers/{key}

        sink Customers for readmodels
          external CustomersApi
            upsert PutCustomer
            remove DeleteCustomer
            read   GetCustomer
            replay none

        concept PersonId : Uuid
        concept PersonName : String

        module Organization
          feature People
            slice StateView Directory
              event PersonRegistered
                personId PersonId
                name     PersonName
              readmodel Listing
                sink Customers
                personId PersonId key
                name     PersonName
              projection BuildListing => Listing
                from PersonRegistered key personId
                  personId = personId
                  name     = name
        """;

    protected IServices _contracts = null!;
    protected IChronicleClient _client = null!;
    protected SemanticExecutionPlan _plan = null!;
    protected ExternalSinkMirrors _mirrors = null!;
    protected readonly List<string> _calls = [];
    protected readonly List<Cratis.Chronicle.Contracts.ExternalServices.AddExternalServicesRequest> _services = [];
    protected readonly List<Cratis.Chronicle.Contracts.ReadModels.RegisterManyRequest> _readModels = [];
    protected readonly List<Cratis.Chronicle.Contracts.Projections.RegisterRequest> _projections = [];
    protected readonly List<SemanticModelLoadDiagnostic> _notes = [];

    protected void Prepare(string source, bool kernelRefusesExternalServices = false)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Model"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("model"), "model", "Model.play", source);
        var compilation = new SemanticModelCompiler().Compile("Model", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics.Select(diagnostic => $"{diagnostic.Code} {diagnostic.Location}: {diagnostic.Message}")));
        _plan = SemanticExecutionPlan.Compile(compilation.Value!.Model).Plan!;
        _mirrors = SemanticExternalSinkMirrors.Lower(_plan, RealizedSinks.From(compilation.Value), service => $"https://{service.ToLowerInvariant()}.example.com");

        _contracts = Substitute.For<IServices>();
        _contracts.EventStores.EnsureEventStore(Arg.Any<EnsureEventStoreRequest>()).Returns(CommandResult.Success(Guid.Empty));
        _contracts.EventTypes.RegisterEventTypes(Arg.Any<RegisterEventTypesRequest>()).Returns(CommandResult.Success(Guid.Empty));
        _contracts.Sequences.TailSequenceNumber(Arg.Any<TailSequenceNumberRequest>()).Returns(QueryResult<EventSequenceTailResponse>.Success(Guid.Empty, new() { SequenceNumber = ulong.MaxValue }));
        _contracts.ExternalServices.AddExternalServices(Arg.Do<Cratis.Chronicle.Contracts.ExternalServices.AddExternalServicesRequest>(request =>
        {
            _calls.Add("services");
            _services.Add(request);
        })).Returns(_ => kernelRefusesExternalServices
            ? CommandResult.Error(Guid.Empty, new InvalidOperationException("The kernel has no external service sink."))
            : CommandResult.Success(Guid.Empty));
        _contracts.ReadModels.RegisterMany(Arg.Do<Cratis.Chronicle.Contracts.ReadModels.RegisterManyRequest>(request =>
        {
            _calls.Add("readmodels");
            _readModels.Add(request);
        })).Returns(Task.CompletedTask);
        _contracts.Projections.Register(Arg.Do<Cratis.Chronicle.Contracts.Projections.RegisterRequest>(request =>
        {
            _calls.Add("projections");
            _projections.Add(request);
        })).Returns(Task.CompletedTask);

        var connection = Substitute.For<IChronicleConnection, IChronicleServicesAccessor>();
        connection.Lifecycle.Returns(new ConnectionLifecycle(NullLogger<ConnectionLifecycle>.Instance));
        ((IChronicleServicesAccessor)connection).Services.Returns(_contracts);
        var store = Substitute.For<IEventStore>();
        store.Name.Returns(new EventStoreName("External"));
        store.Connection.Returns(connection);
        _client = Substitute.For<IChronicleClient>();
        _client.GetEventStore(Arg.Any<EventStoreName>(), Arg.Any<EventStoreNamespaceName?>()).Returns(store);
    }
}
