// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_importing_origin_contracts_with_shared_types;

public class with_invalid_implementation_attachments : given.origin_contract_imports
{
    OriginContractsManifest _manifest = null!;
    (string Case, LoadedSemanticModel Loaded, SemanticId Owner)[] _inputs = null!;
    (string Case, ArtifactRenderPlan Plan, SemanticId Owner)[] _results = null!;

    async Task Establish()
    {
        _manifest = DeliveryManifest().Manifest;
        var loaded = await LoadWithReducer();
        var requirement = loaded.ImplementationRequirements.Single();
        var application = loaded.Model.Application.Id;
        _inputs =
        [
            ("missing identity", loaded with { ImplementationRequirements = [requirement, requirement with { RequirementId = null! }] }, application),
            ("empty identity", loaded with { ImplementationRequirements = [requirement, requirement with { RequirementId = string.Empty }] }, application),
            ("null body", loaded with { ImplementationContents = loaded.ImplementationContents.SetItem(requirement.RequirementId, null!) }, requirement.Source.SemanticId)
        ];
    }

    void Because() => _results = [.. _inputs.Select(item => (item.Case, PlanSelected(_manifest, item.Loaded, application: true), item.Owner))];

    [Fact] void should_emit_no_artifacts() => _results.Where(item => !item.Plan.Artifacts.IsEmpty).Select(item => item.Case).ShouldBeEmpty();
    [Fact]
    void should_report_the_existing_attachment_error_at_its_owner() =>
        _results.Where(item => !item.Plan.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-ESM-020" &&
            diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Artifact == item.Owner)).Select(item => item.Case).ShouldBeEmpty();
}
#endif
