// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSpecificationAdmission;

public class when_a_command_input_is_left_out : Specification
{
    [Theory]
    [InlineData("note", false)]
    [InlineData("kind", true)]
    public void should_refuse_only_a_required_input(string omitted, bool refused)
    {
        var model = invoice_model.Compile("""
            module Billing
              feature Invoices
                slice StateChange AddingNotes
                  command AddNote
                    id String identifier
                    kind String
                    note String optional
                    produces NoteRequested
                      for id
                      kind = kind
                  event NoteRequested
                    kind String
                  specification Adding
                    when AddNote
                      id = "one"
                      kind = "letter"
                      note = "call back"
                    then NoteRequested
                      kind = "letter"
            """);
        var options = new CratisRenderingOptions("Billing", "Billing");
        var request = new ArtifactRenderRequest(
            model,
            SemanticExecutionPlan.Compile(model).Plan,
            CratisRendering.CreateProfile(model.Application.Name, options),
            new(ArtifactRenderScopeKind.Application, model.Application.Id));
        var context = new SemanticApplicationContext(request, options);
        var slice = context.SelectedSlices().Single().Slice;
        var specification = slice.Specifications.Single();
        var input = slice.Commands.Single().Properties.Single(property => property.Name == omitted).Id;

        // A model cannot be created without a required input, so the specification is changed after the model is compiled.
        var changed = specification with { When = specification.When with { Values = [.. specification.When.Values.Where(value => value.TargetProperty != input)] } };
        var diagnostics = new List<ArtifactRenderDiagnostic>();
        SemanticSpecificationAdmission.Validate(context, slice with { Specifications = [changed] }, diagnostics);

        diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(refused ? ["STAGE-ESM-011"] : []);
    }
}
