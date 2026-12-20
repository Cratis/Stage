// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_SemanticCratisAdmission;

public class when_admitting_mixed_occurrence_invocations : given.a_mixed_reaction_trigger
{
    bool _admitted;

    void Establish() => Prepare("PackingRequested");

    void Because() => _admitted = SemanticOccurrenceAdmission.IsAdmitted(_reaction, _context);

    [Fact] void should_still_refuse_the_command_refusal_branch() => _admitted.ShouldBeFalse();
}
