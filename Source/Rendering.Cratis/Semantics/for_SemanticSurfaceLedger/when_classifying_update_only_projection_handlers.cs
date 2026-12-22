// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSurfaceLedger;

public class when_classifying_update_only_projection_handlers
{
    internal const string Source = """
        module Projects
          feature ProjectStatus
            slice StateChange WriteProjects
              command CreateProject
                projectId String identifier
                label String
                produces ProjectCreated
                  for projectId
                  projectId = projectId
                  label = label
              event ProjectCreated
                projectId String
                label String
            slice StateChange RenameProject
              command RenameProject
                projectId String identifier
                label String
                produces ProjectRenamed
                  for projectId
                  projectId = projectId
                  label = label
              event ProjectRenamed
                projectId String
                label String
            slice StateView SeeProjectStatus
              readmodel ProjectStatus
                projectId String key
                label String
              query GetProjectStatus => ProjectStatus optional
                by projectId String
              projection ProjectStatus => ProjectStatus
                from ProjectCreated key projectId
                  label = label
                from ProjectRenamed key projectId update only
                  label = label
        """;

    [Fact]
    void should_classify_the_root_handler_as_rendered() =>
        Assert.Equal(new(SemanticSurfaceDispositionKind.Rendered), SemanticSurfaceLedger.Entries["SemanticProjectionFrom.UpdateOnly"]);
}
