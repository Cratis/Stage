// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.Semantics;
using Xunit;

namespace Cratis.Stage.Contracts.Rendering.for_ArtifactRenderInventory;

public class when_matching_the_scope_owner_json_golden : given.an_inventory
{
    ArtifactRenderPlan _refused = null!;

    void Establish()
    {
        var reason = new ArtifactRenderDiagnostic("STAGE-ESM-004", ArtifactRenderDiagnosticSeverity.Error, "Unsupported semantic shape.", Id(2));
        var feature = new ArtifactRenderConstruct(Id(1), ArtifactRenderConstructKind.Feature, null, ArtifactRenderOutcome.Refused) { SemanticLocator = SemanticAddress.ForFeature(ApplicationIdentity.Create("Projects"), "Projects", "Registration"), RefusalReasons = [reason] };
        _refused = Plan(ArtifactRenderInventory.Create([feature]));
    }

    [Fact]
    void should_pin_every_json_byte_of_a_feature_owner_and_its_weight()
    {
        var root = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (!File.Exists(Path.Combine(root.FullName, "Stage.slnx"))) root = root.Parent;
        var path = Path.Combine(root.FullName, "Source", "Contracts", "Rendering", "for_ArtifactRenderInventory", "scope-owner.golden.json");
        var expected = File.ReadAllText(path, Encoding.UTF8).Replace("$SCOPE$", _request.Scope.Artifact.ToString(), StringComparison.Ordinal);
        Assert.Equal(expected, Encoding.UTF8.GetString(ArtifactRenderReports.Create(_refused, _context).Completeness.Bytes.AsSpan()));
    }
}
