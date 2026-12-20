// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;

namespace Cratis.Stage.Contracts.Semantics.for_SemanticModelLoader.given;

/// <summary>
/// A folder holding a model with one inline screen; a derived specification states whether its data fixes a filter.
/// </summary>
public abstract class a_folder_with_a_filtered_screen : Specification
{
    protected string _root = null!;
    protected SemanticModelLoadResult _result = null!;

    /// <summary>
    /// Gets the lines under <c language="screenplay">data Project[] via query ListProjects</c>.
    /// </summary>
    protected abstract string Filter { get; }

    void Establish()
    {
        _root = Path.Combine(Path.GetTempPath(), $"stage-filtered-screen-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "work.play"), $$"""
            module Work
              feature Projects
                slice StateView List
                  readmodel Project
                    id Uuid key
                    class String
                  query ListProjects => Project[]
                    filter class String optional
                  screen ActiveProjects
                    data Project[] via query ListProjects
            {{Filter}}
            """);
    }

    void Destroy() => Directory.Delete(_root, recursive: true);
}
