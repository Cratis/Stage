// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_an_unknown_constraint_kind : a_rebuildable_world
{
    Exception? _error;

    // Screenplay refuses to compile an undefined kind, so the compiled constraint is changed in place.
    void Establish() => typeof(SemanticConstraint).GetProperty(nameof(SemanticConstraint.Kind))!
        .SetValue(_plan.Constraints["UniqueProjectName"], (SemanticConstraintKind)999);

    void Because() => _error = Catch.Exception(() => SemanticWorldRebuilder.Create(_plan, [_event], 0));

    [Fact] void should_refuse_the_history() => _error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
    [Fact] void should_name_the_constraint() => _error.Message.ShouldContain("UniqueProjectName");
}
