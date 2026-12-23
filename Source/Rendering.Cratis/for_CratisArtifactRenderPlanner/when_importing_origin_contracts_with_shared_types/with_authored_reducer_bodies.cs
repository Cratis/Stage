// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_shared_types;

public class with_authored_reducer_bodies : given.origin_contract_imports
{
    OriginContractsManifest _manifest = null!;
    LoadedSemanticModel _comment = null!;
    LoadedSemanticModel _identifier = null!;
    ArtifactRenderPlan _commentPlan = null!;
    ArtifactRenderPlan _identifierPlan = null!;

    async Task Establish()
    {
        _manifest = DeliveryManifest().Manifest;
        _comment = await LoadWithReducer("// CarrierKind");
        _identifier = await LoadWithReducer("_ = nameof(CarrierKind);");
    }

    void Because()
    {
        _commentPlan = PlanSelected(_manifest, _comment, application: true);
        _identifierPlan = PlanSelected(_manifest, _identifier, application: true);
    }

    [Fact] void should_allow_a_comment_naming_an_imported_type() => _commentPlan.Success.ShouldBeTrue();
    [Fact] void should_emit_no_artifacts_when_an_identifier_names_an_imported_type() => _identifierPlan.Artifacts.ShouldBeEmpty();
    [Fact] void should_locate_the_import_refusal_at_the_body_that_names_the_imported_type() =>
        _identifierPlan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-IMPORT-001" &&
            diagnostic.Artifact == _identifier.ImplementationRequirements.Single().Source.SemanticId);
}
#endif
