// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_attributing_a_colliding_path : Specification
{
    SemanticApplicationContext _context = null!;
    SemanticId _slice;
    CratisArtifactPathConflicts.Owners? _withScaffold;
    CratisArtifactPathConflicts.Owners? _withUnknown;
    CratisArtifactPathConflicts.Owners? _reservedShared;

    void Establish()
    {
        var model = invoice_model.Compile(invoice_model.Source("String", invoice_model.TextSource, invoice_model.OtherTextSource));
        var options = new CratisRenderingOptions("InvoiceApp", "Invoices");
        _context = new(new(model, SemanticExecutionPlan.Compile(model).Plan, CratisRendering.CreateProfile(model.Application.Name, options), new(ArtifactRenderScopeKind.Application, model.Application.Id)), options);
        _slice = _context.AllSlices.Single().Slice.Id;
    }

    void Because()
    {
        var modeled = PlannedArtifact.CreateText("Shared.cs", "modeled", [_slice]);
        _withScaffold = CratisArtifactPathConflicts.Resolve(_context, [modeled, PlannedArtifact.CreateText("shared.cs", "scaffold", [_context.Application.Id])]);
        _withUnknown = CratisArtifactPathConflicts.Resolve(_context, [modeled, PlannedArtifact.CreateText("shared.cs", "unknown", [])]);
        _reservedShared = CratisArtifactPathConflicts.Resolve(_context, [PlannedArtifact.CreateText("Customizations/Shared.cs", "shared", [_context.Application.Id])]);
    }

    [Fact] void should_make_the_modeled_owner_give_way_to_the_scaffold() => _withScaffold!.Slices.Single().Artifact.ShouldEqual(_slice);
    [Fact] void should_not_attribute_an_unknown_owner() => _withUnknown.ShouldBeNull();
    [Fact] void should_not_attribute_a_shared_file_in_the_reserved_directory() => _reservedShared.ShouldBeNull();
}
