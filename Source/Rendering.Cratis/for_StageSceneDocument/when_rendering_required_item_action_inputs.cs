// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;
using Cratis.Stage.Rendering.Cratis.Scene;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_StageSceneDocument;

public class when_rendering_required_item_action_inputs : Specification
{
    [Theory]
    [InlineData(false, "MemberId", " for item", false, "item.memberId")]
    [InlineData(true, "MemberId", " for item", false, null)]
    [InlineData(false, "OtherMemberId", " for item", false, null)]
    [InlineData(false, "MemberId", "", false, null)]
    [InlineData(false, "MemberId", " for item", true, null)]
    public void should_bind_only_hidden_compatible_inputs_of_slice_owned_item_actions(
        bool visible, string rowConcept, string subject, bool free, string? binding)
    {
        var plan = Plan(Source(visible, rowConcept, subject, free, populate: false));
        var document = JsonNode.Parse(plan.Artifacts.Single(artifact => artifact.RelativePath == StageSceneDocument.RelativePath).Bytes.AsSpan())!;
        var screen = document["screens"]!.AsArray().Single(candidate => candidate?["name"]?.GetValue<string>() == "MyLoans")!;
        var action = screen["slotContent"]!.AsObject().SelectMany(slot => slot.Value!.AsArray())
            .Single(element => element?["componentName"]?.GetValue<string>() == "core:action")!["properties"]!;
        (action["actionSubject"]?.GetValue<string>(), action["subjectInputs"]?["memberId"]?["subject"]?.GetValue<string>())
            .ShouldEqual((subject.Length == 0 ? null : "item", binding));
    }

    [Theory]
    [InlineData(false, "MemberId", " for item", false, false, false)]
    [InlineData(true, "MemberId", " for item", false, false, false)]
    [InlineData(false, "OtherMemberId", " for item", false, false, true)]
    [InlineData(false, "MemberId", "", false, false, false)]
    [InlineData(false, "MemberId", " for item", true, false, true)]
    [InlineData(false, "MemberId", " for item", true, true, false)]
    public void should_warn_only_when_the_form_has_no_source_for_the_input(
        bool visible, string rowConcept, string subject, bool free, bool populate, bool warns)
    {
        var plan = Plan(Source(visible, rowConcept, subject, free, populate));
        var warnings = plan.Diagnostics.Where(diagnostic => diagnostic.Code == UnpopulatedItemForms.MissingInputDiagnosticCode).ToArray();
        if (warns)
        {
            Assert.Single(warnings).Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Warning);
        }
        else
        {
            warnings.ShouldBeEmpty();
        }
    }

    static ArtifactRenderPlan Plan(string source)
    {
        var compilation = when_rendering_authoring_documentation.Compile(source);
        var model = compilation.Model;
        var syntax = new ScreenplayCompiler().Compile(source);
        Assert.True(syntax.Success, string.Join("; ", syntax.Diagnostics));
        var legacy = CratisRendering.CreateProfile(model.Application.Name, new("Library", "Library"), StageSceneConversion.Visit(syntax.Value!));
        var profile = CratisRendering.WithScreenPartitions(legacy, compilation);
        var plan = new CratisArtifactRenderPlanner().Plan(new(model, SemanticExecutionPlan.Compile(model).Plan, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id)));
        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics.Select(diagnostic => diagnostic.Message)));
        return plan;
    }

    static string Source(bool visible, string rowConcept, string subject, bool free, bool populate)
    {
        var model = $$"""
            concept ItemId : Uuid
            concept MemberId : String
            concept OtherMemberId : String
            module Library
              form ReturnItemForm for ReturnItem
            {{(populate ? "    populate from item" : string.Empty)}}
                field note label "Note"
            {{(visible ? "    field memberId label \"Member\"" : string.Empty)}}
              feature Loans
                slice StateChange ReturnItem
                  command ReturnItem
                    id ItemId identifier
                    memberId MemberId
                    note String
                    produces ItemReturned
                      for id
                      note = note
                  event ItemReturned
                    note String
                slice StateView MyLoans
                  readmodel Loan
                    id ItemId key
                    name String
                    memberId {{rowConcept}}
                  query LoansOfCaller => Loan[]
            {{(free ? "      uses screen MyLoans" : string.Empty)}}
            """;
        var screen = $$"""
            screen MyLoans
              data Loan[] via query LoansOfCaller
              table Loan
                column name label "Item"
              action ReturnItem{{subject}}
                label "Return"
            """;
        return model + "\n" + string.Join('\n', screen.Split('\n').Select(line => (free ? "    " : "      ") + line));
    }
}
