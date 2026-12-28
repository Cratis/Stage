// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration;

public class when_registering_a_read_model_stored_in_an_external_service : an_external_sink_store
{
    async Task Because()
    {
        Prepare(Source);
        await SemanticChronicleRegistration.Register(_client, "External", new(_plan), Cratis.Stage.Host.SemanticSeedPlan.Empty, notes: _notes, externalSinks: _mirrors);
    }

    [Fact] void should_register_the_service_before_the_read_model_that_uses_it() => _calls.ShouldEqual("services", "readmodels", "projections");
    [Fact] void should_register_the_service_with_the_event_store() => _services.Single().EventStore.ShouldEqual("External");
    [Fact] void should_register_the_service_with_its_write_operations() => _services.Single().ExternalServices.Single().Endpoint.Writes!.Operations.Keys.ShouldContainOnly(["PutCustomer", "DeleteCustomer", "GetCustomer"]);
    [Fact] void should_register_the_read_model_in_the_external_service_sink() => _readModels.Single().ReadModels.Single().Sink.TypeId.ShouldEqual("ExternalService");
    [Fact] void should_not_allow_replay_when_the_sink_says_none() => _readModels.Single().ReadModels.Single().Sink.ExternalService!.Replay.ShouldEqual(Cratis.Chronicle.Contracts.Sinks.ExternalServiceReplay.Disallowed);
    [Fact] void should_register_the_projection_that_produces_it() => _projections.Single().Projections.Single().ReadModel.ShouldEqual(_readModels.Single().ReadModels.Single().Type.Identifier);
    [Fact] void should_report_nothing() => _notes.ShouldBeEmpty();
}
