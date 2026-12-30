// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Xunit;
using ChronicleSinks = Cratis.Chronicle.Contracts.Sinks;

namespace Cratis.Stage.Semantics.for_SemanticExternalSinkMirrors;

/// <summary>
/// A sink that states no replay lowers the replay its operations allow: idempotent writes allow it, a write that is not idempotent
/// does not, and a model that states the operation idempotent lets the sink replay.
/// </summary>
public class when_lowering_sinks_that_leave_replay_to_the_operations : Specification
{
    const string Source = """
        service ByVerb http
          allow writes
          operation PutThing upsert PUT /things/{key}
          operation GetThing read   GET /things/{key}

        service ByPost http
          allow writes
          operation PostThing upsert POST /things/{key}
          operation GetThing  read   GET  /things/{key}

        service Stated http
          allow writes
          operation PostThing upsert POST /things/{key}
            idempotent
          operation GetThing  read   GET  /things/{key}

        sink Verbs for readmodels
          external ByVerb
            upsert PutThing
            read   GetThing

        sink Posts for readmodels
          external ByPost
            upsert PostThing
            read   GetThing

        sink Keyed for readmodels
          external Stated
            upsert PostThing
            read   GetThing

        concept PersonId : Uuid
        concept PersonName : String

        module Organization
          feature People
            slice StateView Directory
              event PersonRegistered
                personId PersonId
                name     PersonName
              readmodel ByVerbListing
                sink Verbs
                personId PersonId key
                name     PersonName
              projection BuildByVerb => ByVerbListing
                from PersonRegistered key personId
                  personId = personId
                  name     = name
              readmodel ByPostListing
                sink Posts
                personId PersonId key
                name     PersonName
              projection BuildByPost => ByPostListing
                from PersonRegistered key personId
                  personId = personId
                  name     = name
              readmodel StatedListing
                sink Keyed
                personId PersonId key
                name     PersonName
              projection BuildStated => StatedListing
                from PersonRegistered key personId
                  personId = personId
                  name     = name
        """;

    ExternalSinkMirrors _result = null!;

    void Because()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Model"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("model"), "model", "Model.play", Source);
        var compilation = new SemanticModelCompiler().Compile("Model", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics));
        var model = ExecutableSemanticModel.Create(compilation.Value!.Model.LanguageVersion, compilation.Value.Model.SemanticVersion, compilation.Value.Model.Application);
        var plan = SemanticExecutionPlan.Compile(model).Plan;
        _result = SemanticExternalSinkMirrors.Lower(plan, RealizedSinks.From(compilation.Value), name => $"https://{name.ToLowerInvariant()}.example.com");
    }

    ChronicleSinks.ExternalServiceReplay ReplayOf(string readModel) => _result.Mirrors.Single(mirror => mirror.ReadModel.ContainerName == readModel).ReadModel.Sink.ExternalService!.Replay;

    [Fact] void should_mirror_every_read_model() => _result.Mirrors.Count.ShouldEqual(3);
    [Fact] void should_allow_replay_when_every_write_is_idempotent_by_its_verb() => ReplayOf("ByVerbListing").ShouldEqual(ChronicleSinks.ExternalServiceReplay.Allowed);
    [Fact] void should_not_allow_replay_when_a_write_is_not_idempotent_by_its_verb() => ReplayOf("ByPostListing").ShouldEqual(ChronicleSinks.ExternalServiceReplay.Disallowed);
    [Fact] void should_allow_replay_when_the_model_states_the_post_idempotent() => ReplayOf("StatedListing").ShouldEqual(ChronicleSinks.ExternalServiceReplay.Allowed);
}
