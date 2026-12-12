// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Arc.Validation;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using OneOf;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_handling_an_empty_text_stream_id : Specification
{
    [Theory]
    [InlineData("V8", "Text", "EmptyText", "other", "")]
    [InlineData("V10", "Skip", "SkippedRouteFailure", false, "", "other")]
    public void should_return_the_esm_validation_message(string root, string commandName, string scenario, params object[] arguments)
    {
        var vector = root.Equals("V8", StringComparison.Ordinal) ? EventRoutesCorpus.V8 : EventRoutesCorpus.ProductionRoutesV10;
        var model = SemanticModelSerializer.Deserialize(vector.EsmBytes.AsSpan());
        var specification = model.Application.Modules.Single().Features.Single().Slices.Single().Specifications.Single(specification => specification.Name == scenario);
        var plan = CratisRendering.Plan(model, SemanticExecutionPlan.Compile(model).Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new(root, root));
        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));

        var assembly = RenderedOutput.Load(plan.Artifacts
            .Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs" && !artifact.RelativePath.StartsWith("Frontend/", StringComparison.Ordinal))
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))));
        var commandType = assembly.GetType($"{root}.M.F.S.{commandName}", throwOnError: true)!;
        var command = Activator.CreateInstance(commandType, arguments);
        var result = Assert.IsType<IOneOf>(commandType.GetMethod("Handle")!.Invoke(command, null), exactMatch: false);

        Assert.IsType<ValidationResult>(result.Value).Message.ShouldEqual(Assert.Single(specification.ThenErrors).Message);
    }
}
