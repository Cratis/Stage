// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_shared_types;

public class with_a_recursive_composite : given.origin_contract_imports
{
    ExecutableSemanticModel _consumer = null!;
    string _manifest = null!;
    CratisPlanResult _result = null!;

    void Establish()
    {
        var (origin, model) = DeliveryManifest(recursive: true);
        _consumer = model;
        _manifest = origin.Write();
    }

    void Because() => _result = PlanImport(ProjectPath, _manifest, _consumer);

    [Fact] void should_match_the_recursive_composite() => _result.Success.ShouldBeTrue();
}
#endif
