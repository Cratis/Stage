// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;
using Xunit;
using static Cratis.Stage.Rendering.Cratis.Semantics.SemanticCommandHandlerAdmission;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticCommandHandlerAdmission.when_classifying_a_handler;

public class with_a_described_handler_requirement
{
    [Theory]
    [InlineData(null, null, "", true)]
    [InlineData("Handler.cs", null, "", false)]
    [InlineData(null, "csharp", "", false)]
    [InlineData(null, null, "hash", false)]
    public void should_allow_degradation_only_for_clean_pending(string? file, string? language, string hash, bool expected)
    {
        var request = with_a_described_handler.Request();
        var requirement = request.ImplementationRequirements.Single() with { File = file, Language = language, ContentHash = hash };
        request = request with { ImplementationRequirements = [requirement] };
        var context = new SemanticApplicationContext(request, new("HandlerApp", "Orders"));
        var command = request.Model.Application.Modules.Single().Features.Single().Slices.Single().Commands.Single();

        CanDegrade(command, context, Classify(command, request)).ShouldEqual(expected);
    }
}
