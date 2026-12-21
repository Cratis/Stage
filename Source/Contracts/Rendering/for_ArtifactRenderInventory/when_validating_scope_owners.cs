// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Rendering.for_ArtifactRenderInventory;

public class when_validating_scope_owners : given.an_inventory
{
    [Theory]
    [InlineData(ArtifactRenderConstructKind.Feature, true)]
    [InlineData(ArtifactRenderConstructKind.Module, true)]
    [InlineData(ArtifactRenderConstructKind.Application, true)]
    [InlineData(ArtifactRenderConstructKind.Command, false)]
    void should_allow_only_a_scope_owner_to_carry_another_artifacts_error(ArtifactRenderConstructKind kind, bool accepts)
    {
        var reason = new ArtifactRenderDiagnostic("STAGE-ESM-004", ArtifactRenderDiagnosticSeverity.Error, "Unsupported semantic shape.", Id(2));
        var owner = new ArtifactRenderConstruct(Id(1), kind, null, ArtifactRenderOutcome.Refused) { SemanticLocator = Locator(1), RefusalReasons = [reason] };
        if (!accepts)
        {
            Catch.Exception(() => ArtifactRenderInventory.Create([owner])).ShouldBeOfExactType<InvalidArtifactRenderContract>();
            return;
        }

        var inventory = ArtifactRenderInventory.Create([owner]);
        Plan(inventory).Inventory!.Constructs.Single().RefusalReasons.Single().ShouldEqual(reason);
    }
}
