// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSurfaceLedger;

public class when_classifying_update_only_projection_handlers
{
    [Fact]
    public void should_refuse_the_update_only_handler()
    {
        var model = invoice_model.Compile("""
            module Projects
              feature ProjectStatus
                slice StateChange RenameProject
                  command RenameProject
                    changeId Uuid identifier
                    projectId Uuid
                    label String
                    produces ProjectRenamed
                      for changeId
                      projectId = projectId
                      label = label
                  event ProjectRenamed
                    projectId Uuid
                    label String
                slice StateView SeeProjectStatus
                  readmodel ProjectStatus
                    projectId Uuid key
                    label String
                  query GetProjectStatus => ProjectStatus optional
                    by projectId Uuid
                  projection BuildProjectStatus => ProjectStatus
                    from ProjectRenamed key projectId update only
                      label = label
            """);
        var projection = model.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Projections).Single();

        var plan = invoice_model.Plan(model);

        Assert.False(plan.CanPublishArtifacts);
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-093" &&
            diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Artifact == projection.Id);
    }
}
