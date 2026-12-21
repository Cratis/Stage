// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_semantic_exclusions.given;

public class a_persisted_reducer_override : for_CratisArtifactRenderPlanner.given.a_register_project_render_request
{
    const string ExcludedSource = """

            slice StateView Totals
              readmodel Total
                totalId String
              query Scoped => Total[]
                scoped to identity
        """;

    protected SemanticId _excludedReadModel;
    protected ArtifactRenderPlan _plan = null!;
    SemanticCompilation _admissible = null!;

    void Establish()
    {
        var application = ApplicationIdentity.Create("Projects");
        var catalog = SemanticIdentityCatalog.Empty(application);
        var slice = SemanticAddress.ForSlice(application, _module.Name, _feature.Name, "Totals");
        _excludedReadModel = catalog.ResolveSemantic(SemanticAddress.ForReadModel(slice, "Total"));
        var source = SemanticSourceDocument.Create(catalog.ResolveDocument("model"), "model", "model.play", Source.TrimEnd() + ExcludedSource);
        var compiled = new SemanticModelCompiler().CompileAdmissible("Projects", SemanticDocumentSet.Create([source], catalog));
        Assert.True(compiled.Compilation.Success, string.Join(Environment.NewLine, compiled.Compilation.Diagnostics));
        Assert.Single(compiled.Exclusions, exclusion => exclusion.Kind == SemanticExclusionKind.Slice);
        _admissible = compiled.Compilation.Value!;
        _request = _request with
        {
            Model = _admissible.Model,
            ExecutionPlan = SemanticExecutionPlan.Compile(_admissible.Model).Plan,
            Scope = new(ArtifactRenderScopeKind.Application, _admissible.Model.Application.Id),
            Exclusions = compiled.Exclusions
        };
    }

    protected static ArtifactRenderInput PersistedOverride(SemanticId readModel) =>
        ReducerConventionInput.Create("Projects", ReducerConvention.Classic with
        {
            Overrides = ImmutableDictionary<SemanticId, ReducerOverride>.Empty.Add(readModel, new("Projects.Registration.Totals.Fold", "Projects/Registration/Totals/Fold.cs"))
        });

    protected ArtifactRenderPlan PlanWith(ArtifactRenderInput input) => _planner.Plan(_request with
    {
        Profile = CratisRendering.WithRealization(CratisRendering.WithReducerConvention(_request.Profile, input), _admissible)
    });

    protected ArtifactRenderPlan PlanWithConventionAfterRealization(ArtifactRenderInput input) => _planner.Plan(_request with
    {
        Profile = CratisRendering.WithReducerConvention(CratisRendering.WithRealization(_request.Profile, _admissible), input)
    });
}
#endif
