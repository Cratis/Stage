// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_reading_an_outside_fact;

public class with_a_decimal_under_a_legacy_stored_schema : a_stored_typed_event
{
    Exception? _error;

    void Establish() => Prepare("Decimal", "12345678901234567.89");

    void Because() => _error = Catch.Exception(() => SemanticWorldRebuilder.Fact(_typedPlan, _stored, evidence: SemanticStorageEvidence.FromStoredSchemas(StoredSchemas)));

    [Fact] void should_refuse_the_fact() => _error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
    [Fact] void should_name_the_event_type() => _error.Message.ShouldContain("ProjectRegistered");
    [Fact] void should_name_the_generation() => _error.Message.ShouldContain("generation 1");
    [Fact] void should_name_the_property() => _error.Message.ShouldContain("value");
}
