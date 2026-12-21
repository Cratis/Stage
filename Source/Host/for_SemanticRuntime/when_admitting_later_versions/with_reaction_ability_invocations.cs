// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_admitting_later_versions;

public class with_reaction_ability_invocations : Specification
{
    SemanticExecutionPlan _plan = null!;
    SemanticRuntimeAdmission _admission = null!;

    void Establish() => _plan = SemanticExecutionPlan.Compile(SemanticModelSerializer.Deserialize(EsmGoldenVectors.Get(51).Bytes.AsSpan()), []).Plan;
    void Because() => _admission = new(_plan);

    [Fact]
    void should_explain_that_live_execution_needs_durable_answer_recovery() => _admission.Blocking.ShouldContain(entry =>
        entry.Details?.StartsWith("STAGE-ESM-016:", StringComparison.Ordinal) == true &&
        entry.Details.Contains("durable invocation ledger", StringComparison.Ordinal) &&
        entry.Details.Contains("answer recovery", StringComparison.Ordinal) &&
        entry.Details.Contains("Specifications", StringComparison.Ordinal));
}
