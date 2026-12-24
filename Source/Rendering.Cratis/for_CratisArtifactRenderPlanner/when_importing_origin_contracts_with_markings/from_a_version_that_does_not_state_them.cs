// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_markings;

public class from_a_version_that_does_not_state_them : given.marked_origin_contracts
{
    CratisPlanResult[] _legacy = null!;
    CratisPlanResult _current = null!;

    void Because()
    {
        var (v2, consumer) = DeliveryManifest();
        var (v3, _) = DeliveryManifest(includeMarkings: true);
        _legacy = [PlanImport(ProjectPath, Manifest("Uuid").Write()), PlanImport(ProjectPath, v2.Write(), consumer)];
        _current = PlanImport(ProjectPath, v3.Write(), consumer);
    }

    [Fact] void should_import_both_legacy_versions() => _legacy.ShouldEachConformTo(result => result.Success);
    [Fact]
    void should_warn_once_for_each_legacy_import() =>
        _legacy.ShouldEachConformTo(result => result.Diagnostics.Count(diagnostic => diagnostic.Code == "STAGE-IMPORT-002" &&
            diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Warning) == 1);
    [Fact] void should_import_the_current_version() => _current.Success.ShouldBeTrue();
    [Fact] void should_not_warn_for_the_current_version() => _current.Diagnostics.ShouldNotContain(diagnostic => diagnostic.Code == "STAGE-IMPORT-002");
}
#endif
