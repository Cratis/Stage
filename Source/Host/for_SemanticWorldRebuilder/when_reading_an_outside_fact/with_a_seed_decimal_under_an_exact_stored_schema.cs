// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_reading_an_outside_fact;

public class with_a_seed_decimal_under_an_exact_stored_schema : a_stored_typed_event
{
    SemanticFact _fact = null!;

    void Establish()
    {
        Prepare("Decimal", "12345678901234567.89", exactSchema: true);
        _stored.Context.CausedBy = new() { Subject = SemanticChronicleRegistration.SeedSubject };
    }

    void Because() => _fact = SemanticWorldRebuilder.Fact(_typedPlan, _stored, evidence: SemanticStorageEvidence.FromStoredSchemas(StoredSchemas));

    [Fact] void should_read_the_seed_decimal_without_a_model_seed() => _fact.Values.Select(value => value.Value).ShouldContain(SemanticValue.Number(12345678901234567.89m));
}
