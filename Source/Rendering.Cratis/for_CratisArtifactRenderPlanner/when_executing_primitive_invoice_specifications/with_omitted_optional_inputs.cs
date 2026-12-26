// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;
using context = Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_executing_primitive_invoice_specifications.with_omitted_optional_inputs.context;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_executing_primitive_invoice_specifications;

// Screenplay's canonical v88 golden, with an optional composite, concept and collections of both that no specification supplies,
// and a command whose optional inputs are left out while it triggers a reaction.
public class with_omitted_optional_inputs(context fixture) : IClassFixture<context>
{
    [Fact] void should_pass_in_the_reference() => fixture.ReferenceFailures.ShouldBeEmpty();
    [Fact] void should_build_debug_without_warnings() => fixture.DebugWarnings.ShouldBeEmpty();
    [Fact] void should_build_release_without_warnings() => fixture.ReleaseWarnings.ShouldBeEmpty();
    [Fact] void should_pass_every_generated_assertion() => fixture.Results.Where(result => result.Outcome != "Passed").ShouldBeEmpty();

    [Theory]
    [InlineData("when_everything_is_supplied")]
    [InlineData("when_empty_values_are_supplied")]
    [InlineData("when_nothing_optional_is_supplied")]
    [InlineData("when_review_without_a_note")]
    public void should_run_the_specification(string name) => fixture.Results.Any(result => result.Matches(className: name, match: GeneratedTestNameMatch.Prefix)).ShouldBeTrue();

    internal const string Source = """
        concept ContactName : String
        type Details
          title String
        module Notebook
          feature Notes
            slice StateChange Taking
              command TakeNote
                noteId String identifier
                kind String
                text String optional
                dueOn Date optional
                labels String[] optional
                details Details optional
                contact ContactName optional
                contacts ContactName[] optional
                attachments Details[] optional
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
                produces when details == null
                  NoteSavedWithoutDetails
                    for noteId
                produces when contact == null
                  NoteSavedWithoutContact
                    for noteId
                produces when contacts == null
                  NoteSavedWithoutContacts
                    for noteId
                produces when attachments == null
                  NoteSavedWithoutAttachments
                    for noteId
              event NoteSavedWithoutDetails
              event NoteSavedWithoutContact
              event NoteSavedWithoutContacts
              event NoteSavedWithoutAttachments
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
                then NoteSavedWithoutDetails
                then NoteSavedWithoutContact
                then NoteSavedWithoutContacts
                then NoteSavedWithoutAttachments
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
                then NoteSavedWithoutDetails
                then NoteSavedWithoutContact
                then NoteSavedWithoutContacts
                then NoteSavedWithoutAttachments
              specification NothingOptionalIsSupplied
                when TakeNote
                  noteId = "n-3"
                  kind = "task"
                then NoteLeftBlank
                then NoteSetAside
                then NoteSavedWithoutDetails
                then NoteSavedWithoutContact
                then NoteSavedWithoutContacts
                then NoteSavedWithoutAttachments
            slice Automation FollowUp
              command StartReview
                reviewId String identifier
                note String optional
                labels String[] optional
                produces when note == null
                  ReviewStarted
                    for reviewId
                    reviewId = reviewId
              command CompleteReview
                reviewId String identifier
                produces ReviewCompleted
                  for reviewId
                  reviewId = reviewId
              event ReviewStarted
                reviewId String
              event ReviewCompleted
                reviewId String
              reaction Reviewer
                when ReviewStarted
                  invokes CompleteReview
                    reviewId = reviewId
              specification ReviewWithoutANote
                when StartReview
                  reviewId = "r-1"
                then ReviewStarted
                  reviewId = "r-1"
                then ReviewCompleted
                  reviewId = "r-1"
                then invokes CompleteReview
                  reviewId = "r-1"
        """;

    public class context : a_generated_invoice_application
    {
        protected override string InvoiceSource => with_omitted_optional_inputs.Source;
        public string[] ReferenceFailures { get; private set; } = [];

        async Task Because()
        {
            var model = invoice_model.Compile(InvoiceSource);
            model.SemanticVersion.ShouldEqual(SemanticVersion.V88);
            var plan = Assert.IsType<SemanticExecutionPlan>(SemanticExecutionPlan.Compile(model).Plan);
            var runner = new SemanticSpecificationRunner();
            ReferenceFailures = [.. plan.Specifications.Values.Where(specification => !runner.Run(plan, specification.Id).Passed).Select(specification => specification.Name)];
            await VerifyGeneratedApplication();
        }
    }
}
#endif
