// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_SemanticCratisAdmission;

public class when_admitting_mixed_event_invocations : given.a_mixed_reaction_trigger
{
    readonly List<ArtifactRenderDiagnostic> _diagnostics = [];

    void Establish() => Prepare("OrderPacked");

    // The member gate rejects the ability before this admission pass in a render request.
    void Because() => SemanticCratisAdmission.Evaluate(_context, [_located], _diagnostics);

    [Fact]
    void should_still_refuse_the_command_refusal_value() =>
        _diagnostics.Where(diagnostic => diagnostic.Artifact == _reaction.Id).Select(diagnostic => diagnostic.Code).ShouldContainOnly(["STAGE-ESM-039"]);
}
