// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_named_sinks.given;
using Cratis.Stage.Rendering.Cratis.Realization;
using Cratis.Stage.Rendering.Cratis.Scaffolding;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks;

/// <summary>
/// Renders the typed builder per verb, the statement the model makes about idempotency, and the gRPC choice the client requires.
/// </summary>
public class with_idempotency_in_the_operations : Specification
{
    const string Verbs = """
        service Verbs http
          allow writes
          operation PutThing    upsert PUT    /things/{key}
          operation PostThing   upsert POST   /things/{key}
          operation PatchThing  upsert PATCH  /things/{key}
          operation DeleteThing remove DELETE /things/{key}
          operation PostRemoval remove POST   /things/{key}/removal
          operation GetThing    read   GET    /things/{key}
          operation OverPost    upsert POST   /over/{key}
            idempotent
          operation OverPut     upsert PUT    /over/{key}
            not idempotent
          operation OverDelete  remove DELETE /over/{key}
            header X-Tenant "acme"
            not idempotent

        service VerbsGrpc grpc
          allow writes
          operation PutIt    upsert verbs.Things/Put
            key thingId
            body thing
            idempotent
          operation RemoveIt remove verbs.Things/Remove
            key thingId
            not idempotent
          operation GetIt    read   verbs.Things/Get
            key thingId

        """;

    const string Indent = "";

    string[] _chain = null!;
    string _readModel = null!;
    string _unstated = null!;

    void Because()
    {
        var compilation = a_model_with_external_service_sinks.Compile(Verbs + a_model_with_external_service_sinks.Services + a_model_with_external_service_sinks.Source);

        // The services reach the renderer through the hashed sinks input, so what is rendered is what survives that round trip.
        var profile = a_model_with_named_sinks.Profile(compilation);
        SinksInput.TryRead(profile, compilation.Model, out var sinks).ShouldBeTrue();
        _chain = [.. sinks.ExternalServices.SelectMany(service => ExternalServicesScaffold.Chain(service, "url", Indent))];
        var stated = a_model_with_external_service_sinks.Plan(compilation);
        _readModel = a_model_with_external_service_sinks.Text(stated, "Directory.cs");
        var withoutReplay = a_model_with_external_service_sinks.Compile(a_model_with_external_service_sinks.Services.Replace("    replay allowed\n", string.Empty, StringComparison.Ordinal).Replace("    replay none\n", string.Empty, StringComparison.Ordinal) + a_model_with_external_service_sinks.Source);
        var plan = a_model_with_external_service_sinks.Plan(withoutReplay);
        _unstated = a_model_with_external_service_sinks.Text(plan, "Directory.cs");
    }

    string Line(string operation) => _chain.Single(line => line.Contains($"(\"{operation}\"", StringComparison.Ordinal)).Trim();

    [Fact] void should_render_put_upsert_with_no_statement_when_the_model_says_nothing() => Line("PutThing").ShouldEqual(".HttpPutUpsert(\"PutThing\", \"/things/{key}\")");
    [Fact] void should_render_post_upsert_with_no_statement_when_the_model_says_nothing() => Line("PostThing").ShouldEqual(".HttpPostUpsert(\"PostThing\", \"/things/{key}\")");
    [Fact] void should_render_patch_upsert_with_no_statement_when_the_model_says_nothing() => Line("PatchThing").ShouldEqual(".HttpPatchUpsert(\"PatchThing\", \"/things/{key}\")");
    [Fact] void should_render_delete_remove_with_no_statement_when_the_model_says_nothing() => Line("DeleteThing").ShouldEqual(".HttpDeleteRemove(\"DeleteThing\", \"/things/{key}\")");
    [Fact] void should_render_post_remove_with_no_statement_when_the_model_says_nothing() => Line("PostRemoval").ShouldEqual(".HttpPostRemove(\"PostRemoval\", \"/things/{key}/removal\")");
    [Fact] void should_render_get_read_without_a_statement() => Line("GetThing").ShouldEqual(".HttpGetRead(\"GetThing\", \"/things/{key}\")");
    [Fact] void should_override_a_non_idempotent_verb_when_the_model_says_idempotent() => Line("OverPost").ShouldEqual(".HttpPostUpsert(\"OverPost\", \"/over/{key}\", operation => operation.Idempotent())");
    [Fact] void should_override_an_idempotent_verb_when_the_model_says_not_idempotent() => Line("OverPut").ShouldEqual(".HttpPutUpsert(\"OverPut\", \"/over/{key}\", operation => operation.NotIdempotent())");
    [Fact] void should_state_idempotency_after_the_other_configuration() => Line("OverDelete").ShouldEqual(".HttpDeleteRemove(\"OverDelete\", \"/over/{key}\", operation => operation.WithHeader(\"X-Tenant\", \"acme\").NotIdempotent())");
    [Fact] void should_require_the_choice_for_a_grpc_upsert() => Line("PutIt").ShouldEqual(".GrpcUpsert(\"PutIt\", \"verbs.Things/Put\", \"thingId\", global::Cratis.Chronicle.ExternalServices.ExternalServiceIdempotency.Idempotent, bodyField: \"thing\")");
    [Fact] void should_require_the_choice_for_a_grpc_remove() => Line("RemoveIt").ShouldEqual(".GrpcRemove(\"RemoveIt\", \"verbs.Things/Remove\", \"thingId\", global::Cratis.Chronicle.ExternalServices.ExternalServiceIdempotency.NotIdempotent)");
    [Fact] void should_render_a_grpc_read_without_a_statement() => Line("GetIt").ShouldEqual(".GrpcRead(\"GetIt\", \"verbs.Things/Get\", \"thingId\")");
    [Fact] void should_render_the_replay_the_model_states() => _readModel.ShouldContain("Read = \"GetCustomer\", Replay = ExternalServiceReplay.Allowed)]");
    [Fact] void should_leave_replay_out_when_the_model_says_nothing() => _unstated.ShouldContain("Read = \"GetCustomer\")]");
    [Fact] void should_not_render_a_replay_value_when_the_model_says_nothing() => _unstated.ShouldNotContain("Replay =");
}
#endif
