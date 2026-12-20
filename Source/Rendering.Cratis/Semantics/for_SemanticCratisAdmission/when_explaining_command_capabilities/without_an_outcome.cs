// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticCratisAdmission.when_explaining_command_capabilities;

public class without_an_outcome : given.a_command_model
{
    // Screenplay will not compile a v1 handler without a production, so exercise admission with that shape directly.
    void Establish() => _command = _command with
    {
        Produces = [],
        Response = null,
        Handler = new SemanticCommandHandler("handler", 1)
    };

    void Because() => Evaluate();

    [Fact]
    void should_refuse_the_handler_without_an_outcome() =>
        _diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Severity, diagnostic.Artifact))
            .ShouldContainOnly([("STAGE-ESM-005", ArtifactRenderDiagnosticSeverity.Error, _command.Id)]);
}
