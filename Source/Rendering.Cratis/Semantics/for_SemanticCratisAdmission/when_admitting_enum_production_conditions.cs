// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticCratisAdmission;

public class when_admitting_enum_production_conditions : Specification
{
    const string Source = """
        concept DealId : Uuid
        concept Stage : Enum
          open = 0
          won = 1
        module Sales
          feature Deals
            slice StateChange MoveDeal
              command MoveDeal
                id DealId identifier
                stage Stage
                produces when stage == won
                  DealWon
                    for id
              event DealWon
        """;

    SemanticApplicationContext _context = null!;
    LocatedSemanticSlice _located = null!;

    void Establish()
    {
        var model = invoice_model.Compile(Source);
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan, CratisRendering.CreateProfile("Crm", new("Crm", "Crm")), new(ArtifactRenderScopeKind.Application, model.Application.Id));
        _context = new(request, new("Crm", "Crm"));
        _located = _context.SelectedSlices().Single();
    }

    [Theory]
    [InlineData(SemanticComparisonOperator.Equal)]
    [InlineData(SemanticComparisonOperator.NotEqual)]
    void should_admit_equality_with_a_member(SemanticComparisonOperator operation) => Evaluate(operation, false).ShouldBeEmpty();

    [Theory]
    [InlineData(SemanticComparisonOperator.GreaterThan, false)]
    [InlineData(SemanticComparisonOperator.Equal, true)]
    void should_name_the_event_and_the_operand_it_cannot_render(SemanticComparisonOperator operation, bool optional)
    {
        var refusal = Evaluate(operation, optional).Single(diagnostic => diagnostic.Code == "STAGE-ESM-006");
        (refusal.Message.Contains("'DealWon'", StringComparison.Ordinal), refusal.Message.Contains("'stage'", StringComparison.Ordinal)).ShouldEqual((true, true));
    }

    ArtifactRenderDiagnostic[] Evaluate(SemanticComparisonOperator operation, bool optional)
    {
        var command = _located.Slice.Commands.Single();
        var produced = command.Produces.Single();
        var changed = command with
        {
            Properties = [.. command.Properties.Select(property => property.Name == "stage" ? property with { Type = property.Type with { IsOptional = optional } } : property)],
            Produces = [produced with { When = (SemanticComparison)produced.When! with { Operator = operation } }]
        };
        return [.. SemanticCratisAdmission.Evaluate(_context, [_located with { Slice = _located.Slice with { Commands = [changed] } }]).Where(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error)];
    }
}
