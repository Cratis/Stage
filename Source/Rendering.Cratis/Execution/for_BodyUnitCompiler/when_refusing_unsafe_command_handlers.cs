// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Execution.for_BodyUnitCompiler;

public class when_refusing_unsafe_command_handlers : Specification
{
    [Theory]
    [InlineData("File.Exists(\"unused.txt\");", false)]
    [InlineData("System.Diagnostics.Process.GetCurrentProcess();", false)]
    [InlineData("new HttpClient();", false)]
    [InlineData("++global::HandlerState.Value;", true)]
    [InlineData("Thread.Sleep(0);", false)]
    void should_refuse_the_handler_without_emitting(string statement, bool injectField)
    {
        var body = statement + " " + handler_model.Body;
        var request = handler_model.Request(injectField ? handler_model.Body : body);
        var loaded = new LoadedSemanticModel(request.Model, request.ExecutionPlan)
        {
            ImplementationRequirements = request.ImplementationRequirements,
            TypedContextDescriptors = request.TypedContextDescriptors,
            ImplementationContents = request.ImplementationContents
        };
        var directory = Path.Combine(AppContext.BaseDirectory, "body-unit-cache", Guid.NewGuid().ToString("N"));
        var emissions = 0;
        var entry = BodyUnitCompiler.CompileHandler(
            BodyUnitCompiler.CreateContext(loaded),
            loaded.ImplementationRequirements.Single(),
            directory,
            (() => emissions++, (context, command) =>
            {
                var unit = BodyUnitSources.RenderHandler(context, command);
                if (!injectField) return unit;

                // A body cannot declare a field, so supply one in the rendered declarations.
                return unit with
                {
                    Source = unit.Source.Replace(handler_model.Body, body, StringComparison.Ordinal) +
                        "\ninternal static class HandlerState { internal static int Value = 0; }"
                };
            }
        ));
        Assert.False(entry.Admitted, entry.DiagnosticMessage);
        entry.DiagnosticCode.ShouldEqual("STAGE-ESM-022");
        emissions.ShouldEqual(0);
    }
}
#endif
