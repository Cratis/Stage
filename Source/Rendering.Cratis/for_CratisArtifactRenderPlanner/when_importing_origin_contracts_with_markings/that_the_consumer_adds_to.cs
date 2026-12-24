// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_markings;

public class that_the_consumer_adds_to : given.marked_origin_contracts
{
    ExecutableSemanticModel _consumer = null!;
    OriginContractsManifest _unmarkedCollection = null!;
    OriginContractsManifest _unmarkedMember = null!;
    CratisPlanResult _collection = null!;
    CratisPlanResult _member = null!;

    void Establish()
    {
        var (origin, consumer) = DeliveryManifest(includeMarkings: true);
        _consumer = MarkConcept(consumer, new(new("health"), null));
        _unmarkedCollection = MarkCompositeMember(origin, "label", ["personal", "special:health"]);
        _unmarkedMember = MarkCompositeMember(origin, "label", ["personal"]);
    }

    void Because()
    {
        _collection = PlanImport(ProjectPath, _unmarkedCollection.Write(), _consumer);
        _member = PlanImport(ProjectPath, _unmarkedMember.Write(), _consumer);
    }

    [Fact] void should_allow_more_markings_on_an_element_the_consumer_reconstructs() => _collection.Success.ShouldBeTrue();
    [Fact] void should_refuse_more_markings_on_a_member_of_an_imported_type() => _member.Success.ShouldBeFalse();
    [Fact] void should_emit_no_artifacts_for_the_refused_import() => _member.Artifacts.ShouldBeEmpty();
    [Fact]
    void should_name_the_marking_missing_at_the_origin() =>
        _member.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-IMPORT-001").Message
            .ShouldContain("property 'delivery.label' would replace protected concept 'ShipmentOrderId', but the origin does not mark it special:health");
}
#endif
