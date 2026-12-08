// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Specifications;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost;

public class when_loading_a_form_field_picker : given.a_model_path
{
    const string Source = """
        module Confirmations
          form ReviewForm for Review
            field reviewer
              choose from query AllReviewers show name
          feature Reviews
            slice StateChange Review
              command Review
                id Uuid identifier
                reviewer Uuid
                produces ReviewRecorded
                  for id
                  reviewer = reviewer
              event ReviewRecorded
                reviewer Uuid
            slice StateView Reviewers
              readmodel ReviewerRow
                id Uuid key
                name String
              query AllReviewers => ReviewerRow[]
        """;

    [Fact]
    public async Task should_offer_the_picker_in_the_semantic_routes_without_warning_about_the_form()
    {
        await File.WriteAllTextAsync(_path, given.SceneModelSource.ForEngine("semantic") + "\n" + Source);
        var issues = new List<StageUnsupportedIssue>();
        var (model, scene) = await SemanticHost.LoadModel(_path, issues);
        issues.ShouldBeEmpty();
        model.ShouldNotBeNull();
        scene.ShouldNotBeNull();
        scene.ConversionDiagnostics.ShouldNotContain(diagnostic => diagnostic.Code == UiSyntaxAdmission.PickerDiagnosticCode);

        await using var app = WebApplication.CreateBuilder().Build();
        var routes = StageRoutes.For(new StageSceneRoutes(scene, app.Services, NullLogger.Instance), model.Model);
        var reference = JsonNode.Parse(routes.CommandSchemas["Review"])!["properties"]!["reviewer"]!["x-reference"]!;
        reference["query"]!.GetValue<string>().ShouldEqual("AllReviewers");
        reference["value"]!.GetValue<string>().ShouldEqual("id");
        reference["label"]!.GetValue<string>().ShouldEqual("name");
    }

    [Fact]
    public async Task should_keep_the_legacy_warning_without_refusing_the_model()
    {
        await File.WriteAllTextAsync(_path, given.SceneModelSource.ForEngine("eventmodel") + "\n" + Source);
        var issues = new List<StageUnsupportedIssue>();
        var legacy = await EventModelHost.LoadModel(_path, issues);
        issues.ShouldBeEmpty();
        legacy.ShouldNotBeNull();
        legacy.Scene.ConversionDiagnostics.ShouldContain(diagnostic => diagnostic.Code == UiSyntaxAdmission.PickerDiagnosticCode && diagnostic.Path == "reviewer");
    }
}
