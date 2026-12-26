// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Specifications.Commands;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_running_the_v88_golden_vector
{
    // The source of Screenplay's canonical v88 golden.
    const string Source = """
        module Notebook
          feature Notes
            slice StateChange Taking
              command TakeNote
                noteId String identifier
                kind String
                text String optional
                dueOn Date optional
                labels String[] optional
                produces when text != null
                  NoteTaken
                    for noteId
                    text = text
                produces when text == null
                  NoteLeftBlank
                    for noteId
                produces when kind == "task" and dueOn != null
                  NoteScheduled
                    for noteId
                    dueOn = dueOn
                produces when labels != null and kind == "task"
                  NoteLabelled
                    for noteId
                    labels = labels
                produces when text == null or kind == "draft"
                  NoteSetAside
                    for noteId
              event NoteTaken
                text String
              event NoteLeftBlank
              event NoteScheduled
                dueOn Date
              event NoteLabelled
                labels String[]
              event NoteSetAside
              specification EverythingIsSupplied
                when TakeNote
                  noteId = "n-1"
                  kind = "task"
                  text = "Call the supplier"
                  dueOn = "2026-12-24"
                  labels
                    item "phone"
                then NoteTaken
                  text = "Call the supplier"
                then NoteScheduled
                  dueOn = "2026-12-24"
                then NoteLabelled
                  labels
                    item "phone"
              specification EmptyValuesAreSupplied
                when TakeNote
                  noteId = "n-2"
                  kind = "task"
                  text = ""
                  labels none
                then NoteTaken
                  text = ""
                then NoteLabelled
                  labels none
              specification NothingOptionalIsSupplied
                when TakeNote
                  noteId = "n-3"
                  kind = "task"
                then NoteLeftBlank
                then NoteSetAside
        """;

    [Theory]
    [InlineData("EverythingIsSupplied")]
    [InlineData("EmptyValuesAreSupplied")]
    [InlineData("NothingOptionalIsSupplied")]
    public async Task should_pass(string name)
    {
        var result = await Run(Plan(), name);

        Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed, $"{name}: {result.Outcome} {string.Join(" | ", result.Failures)} {result.Unsupported}");
    }

    // A model cannot be created without a required input, so the completed request is compared with the reference evaluator directly.
    [Fact]
    public void should_still_reject_a_command_without_a_required_input()
    {
        var plan = Plan();
        var specification = plan.Specifications.Values.Single(candidate => candidate.Name == "NothingOptionalIsSupplied");
        var command = plan.Commands[specification.When.Command];
        var kind = command.Properties.Single(property => property.Name == "kind").Id;
        var incomplete = specification with { When = specification.When with { Values = [.. specification.When.Values.Where(value => value.TargetProperty != kind)] } };

        var values = incomplete.WithOmittedInputs(plan.Commands).When.Values;

        values.Any(value => value.TargetProperty == kind).ShouldBeFalse();
        var reference = Assert.IsType<SemanticRejected>(new SemanticEvaluator().Execute(plan, SemanticWorld.Empty, new SemanticExecutionRequest(command.Id, values, [], [])));
        (reference.Category, SemanticConceptValues.RequestFailure(plan, command, values)).ShouldEqual((SemanticRejectionCategory.Contract, reference.Details));
    }

    static async Task<SemanticSpecificationRunRecord> Run(SemanticExecutionPlan plan, string name) =>
        (await new SemanticSpecificationExecutor().Run(plan, new([plan.Specifications.Values.Single(candidate => candidate.Name == name).Id]), new())).Results.Single();

    static SemanticExecutionPlan Plan()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Notebook"));
        var compilation = new SemanticModelCompiler().Compile("Notebook", SemanticDocumentSet.Create([SemanticSourceDocument.Create(catalog.ResolveDocument("model"), "model", "model.play", Source)], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        compilation.Value.Model.SemanticVersion.ShouldEqual(SemanticVersion.V88);
        return Assert.IsType<SemanticExecutionPlan>(SemanticExecutionPlan.Compile(compilation.Value.Model).Plan);
    }
}
