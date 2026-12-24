// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_shared_types;

public class with_an_enum_from_version_one : given.origin_contract_imports
{
    ExecutableSemanticModel _consumer = null!;
    SemanticId _foreign;
    string _manifest = null!;
    CratisPlanResult _result = null!;

    void Establish()
    {
        var (origin, model) = DeliveryManifest();
        var contract = origin.Events.Single();
        var carrier = contract.Properties.Single(property => property.Kind == "enum");
        var legacy = new OriginContractsManifest(1, origin.EventStore, origin.Project, origin.Types, [contract with { Properties = [carrier], Shape = OriginContractsManifest.Shape([carrier]) }]);
        _consumer = model;
        _foreign = ForeignEvent(model).Id;
        _manifest = legacy.Write();
    }

    void Because() => _result = PlanImport(ProjectPath, _manifest, _consumer);

    [Fact] void should_emit_no_artifacts() => _result.Artifacts.ShouldBeEmpty();
    [Fact]
    void should_require_a_new_manifest_for_the_enum_property() =>
        _result.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-IMPORT-001" && diagnostic.Artifact == _foreign &&
            diagnostic.Message.Contains("carrier", StringComparison.Ordinal));
}
#endif
