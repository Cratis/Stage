// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_StageSceneDocument;

public class when_rendering_an_item_action_form : Specification
{
    [Theory]
    [InlineData("", 1)]
    [InlineData("    populate from item", 0)]
    public void should_warn_only_when_the_form_has_no_populate_source(string populate, int expected)
    {
        var source = $$"""
            module Library
              form EditBookForm for EditBook
            {{populate}}
                columns manual
                  column title label "Title"
              feature Books
                screen Books
                  table Book as AllBooks
                    column title label "Title"
                  action EditBook for item
                    with id from item.id
                slice StateChange EditBook
                  command EditBook
                    id Uuid identifier
                    title String
                    produces BookEdited
                      for id
                      title = title
                  event BookEdited
                    title String
                slice StateView Books
                  readmodel Book
                    id Uuid key
                    title String
                  query AllBooks => Book[]
                  uses screen Books
                  projection BooksProjection => Book
                    from BookEdited
                      id = $eventSourceId
                      title = title
            """;
        var model = invoice_model.Compile(source);
        var syntax = new ScreenplayCompiler().Compile(source);
        Assert.True(syntax.Success, string.Join("; ", syntax.Diagnostics));
        var profile = CratisRendering.CreateProfile(model.Application.Name, new("Library", "Library"), StageSceneConversion.Visit(syntax.Value!));
        var plan = new CratisArtifactRenderPlanner().Plan(new(model, SemanticExecutionPlan.Compile(model).Plan, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id)));

        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics.Select(diagnostic => diagnostic.Message)));
        var warnings = plan.Diagnostics.Where(diagnostic => diagnostic.Code == UnpopulatedItemForms.DiagnosticCode).ToArray();
        warnings.Length.ShouldEqual(expected);
        Assert.All(warnings, warning => warning.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Warning));
    }
}
