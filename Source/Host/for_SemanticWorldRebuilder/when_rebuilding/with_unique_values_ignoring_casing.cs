// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_unique_values_ignoring_casing : given.a_registration_history
{
    [Fact]
    void should_refuse_another_casing() => Catch.Exception(() => Rebuild(
        Plan("unique name on Registered", "ignore casing"),
        Registered(First, "anna"),
        Registered(Second, "ANNA"))).ShouldBeOfExactType<SemanticWorldRebuildRefused>();
}
