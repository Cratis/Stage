// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Diagnostics;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticDispatchIntents.when_scanning;

[PerFactSpecificationLifecycle]
public class with_an_unknown_generation : given.stored_intents
{
    [Fact]
    void should_exclude_a_record_of_generation_two()
    {
        var inventory = SemanticDispatchIntents.Scan([Stored(0, generation: 2)]);
        inventory.Committed.ShouldBeEmpty();
        inventory.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["STAGE-ESM-096"]);
        inventory.Diagnostics[0].Message.ShouldContain("generation 2");
    }

    [Fact]
    void should_exclude_a_record_with_generational_content()
    {
        var stored = Stored(0);
        stored.GenerationalContent = [new(2, "{}")];
        var inventory = SemanticDispatchIntents.Scan([stored]);
        inventory.Committed.ShouldBeEmpty();
        inventory.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["STAGE-ESM-096"]);
    }

    [Fact]
    void should_exclude_a_generation_one_record_with_a_revision_without_echoing_values()
    {
        var stored = Stored(0);
        stored.Revisions = [new() { Generation = 1, Content = Content() }];
        var inventory = SemanticDispatchIntents.Scan([stored]);
        inventory.Committed.ShouldBeEmpty();
        inventory.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["STAGE-ESM-096"]);
        inventory.Diagnostics[0].Severity.ShouldEqual(DiagnosticSeverity.Warning);
        inventory.Diagnostics[0].Message.ShouldNotContain(Cause);
        inventory.Diagnostics[0].Message.ShouldNotContain(Reference);
    }
}
