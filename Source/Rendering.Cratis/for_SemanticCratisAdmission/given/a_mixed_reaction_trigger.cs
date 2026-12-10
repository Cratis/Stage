// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticAutomationArtifactRenderer.given;

namespace Cratis.Stage.Rendering.Cratis.for_SemanticCratisAdmission.given;

public abstract class a_mixed_reaction_trigger : Specification
{
    private protected SemanticApplicationContext _context = null!;
    private protected LocatedSemanticSlice _located = null!;
    private protected SemanticReaction _reaction = null!;

    private protected void Prepare(string sourceName)
    {
        var model = an_automation.Compile($$"""
            trigger PackingRequested
              parcelId String
            module Shipping
              feature Pickup
                slice Automation RecordPacking
                  event OrderPacked
                    parcelId String
                  event PackingRecorded
                  event PackingRefused
                    message String
                  command RecordPacking
                    parcelId String identifier
                    validate
                      parcelId not empty message $strings.parcel.required
                    produces PackingRecorded
                      for parcelId
                  reaction PickupBooking
                    when {{sourceName}}
                      invokes RecordPacking
                        parcelId = parcelId
                        on refused by validation
                          produces PackingRefused
                            for parcelId
                            message = $refusal.message
            """);
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, CratisRendering.CreateProfile("Shipping", new("Shipping", "Shipping")), new(ArtifactRenderScopeKind.Application, model.Application.Id));
        _context = new(request, new("Shipping", "Shipping"));
        _located = _context.SelectedSlices().Single(slice => slice.Slice.Kind == SemanticSliceKind.Automation);
        var commandTrigger = _located.Slice.Reactions.Single().Triggers.Single();
        var golden = SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(53).Bytes.AsSpan());
        var reaction = SemanticVersionFeatures.Slices(golden.Application).SelectMany(slice => slice.Reactions).Single(reaction => reaction.Name == "PickupBooking");
        var ability = reaction.Triggers.Single().Invokes.Single();
        _reaction = _located.Slice.Reactions.Single() with { Triggers = [commandTrigger with { Invokes = [ability, commandTrigger.Invokes.Single()] }] };
        _located = _located with { Slice = _located.Slice with { Reactions = [_reaction] } };
    }
}
