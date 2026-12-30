// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Realization;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks;

public class with_a_reducer_in_an_external_service : Specification
{
    const string Services = """
        service Ledger grpc
          allow writes
          operation PutTotal upsert ledger.Totals/Put
            key totalId
            idempotent
          operation GetTotal read ledger.Totals/Get
            key totalId

        sink Totals for readmodels
          external Ledger
            upsert PutTotal
            read   GetTotal
            replay none

        """;

    ArtifactRenderPlan _plan = null!;
    string _total = null!;

    async Task Because()
    {
        var source = Services + when_rendering_a_pure_reducer.Source.Replace("      readmodel Total\n", "      readmodel Total\n        sink Totals\n", StringComparison.Ordinal);
        var loaded = await when_rendering_a_pure_reducer.Load(source);
        var profile = SinksInput.With(CratisRendering.CreateProfile("Projects", new("Projects", "Projects")), loaded.Realization.Sinks);
        _plan = new CratisArtifactRenderPlanner().Plan(new(loaded.Model, SemanticExecutionPlan.Compile(loaded.Model).Plan, profile, new(ArtifactRenderScopeKind.Application, loaded.Model.Application.Id))
        {
            ImplementationRequirements = loaded.ImplementationRequirements,
            ImplementationContents = loaded.ImplementationContents,
            TypedContextDescriptors = loaded.TypedContextDescriptors
        });
        _total = System.Text.Encoding.UTF8.GetString(_plan.Artifacts.Single(artifact => artifact.RelativePath.EndsWith("Totals.cs", StringComparison.Ordinal)).Bytes.AsSpan());
    }

    [Fact] void should_render_successfully() => Assert.True(_plan.Success, string.Join("; ", _plan.Diagnostics));
    [Fact] void should_store_the_reduced_state_in_the_service() => _total.ShouldContain("[ExternalServiceSink(\"Ledger\", \"PutTotal\", Read = \"GetTotal\", Replay = ExternalServiceReplay.None)]");
    [Fact] void should_answer_the_keyed_snapshot_lookup_through_the_read_back_of_the_service() => _total.ShouldContain("readModels.GetInstanceById<Total>(id)");
}
#endif
