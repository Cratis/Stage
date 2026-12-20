// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs.given;

public class a_localized_model : Specification
{
    protected const string English = "project.name = \"Project name is required\"\nshared.required = \"Required\"\ntitle = \"It''s '{braces}' for {name}\"\n";
    protected const string Norwegian = "project.name = \"Prosjektnavn er påkrevd\"\ntitle = \"Det er '{braces}' for {name}\"\n";

    protected const string Source = """
        concept ProjectId : Uuid
        concept ProjectName : String
        module Projects
          feature Registration
            slice StateChange RegisterProject
              command RegisterProject
                projectId ProjectId identifier
                name ProjectName
                validate
                  name not empty message $strings.project.name
                produces ProjectRegistered
                  for projectId
                  projectId = projectId
                  name = name
              event ProjectRegistered
                projectId ProjectId
                name ProjectName
            slice StateChange RenameProject
              command RenameProject
                projectId ProjectId identifier
                name ProjectName
                validate
                  name not empty message $strings.shared.required
                produces ProjectRenamed
                  for projectId
                  projectId = projectId
                  name = name
              event ProjectRenamed
                projectId ProjectId
                name ProjectName
            slice StateChange CorrectProject
              command CorrectProject
                projectId ProjectId identifier
                name ProjectName
                validate
                  name not empty message $strings.shared.required
                produces ProjectCorrected
                  for projectId
                  projectId = projectId
                  name = name
              event ProjectCorrected
                projectId ProjectId
                name ProjectName
        """;

    protected ArtifactRenderPlan _plan = null!;

    protected static Dictionary<string, string> Strings() => new()
    {
        ["projects.en.strings"] = English,
        ["projects.nb-no.strings"] = Norwegian
    };

    protected static ArtifactRenderPlan PlanInvoiceSummary(params (string Locale, string Message)[] summaries)
    {
        var catalogs = new Dictionary<string, string> { ["projects.en.strings"] = English };
        foreach (var (locale, message) in summaries)
        {
            var path = $"projects.{locale}.strings";
            catalogs[path] = catalogs.GetValueOrDefault(path) + $"invoices.summary = \"{message}\"\n";
        }

        return Plan(catalogs);
    }

    protected static ArtifactRenderPlan Plan(IReadOnlyDictionary<string, string>? strings, string? defaultLocale = "en", string source = Source, string playPath = "Projects.play", string? slice = null)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Projects"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("projects"), "projects", playPath, source);
        var compilation = new SemanticModelCompiler().Compile("Projects", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics));
        var model = compilation.Value!.Model;
        var profile = CratisRendering.CreateProfile(model.Application.Name, new("Projects", "Projects"), Scene(source), strings, strings is null ? null : defaultLocale);
        return new CratisArtifactRenderPlanner().Plan(new(
            model,
            SemanticExecutionPlan.Compile(model).Plan,
            profile,
            slice is null
                ? new(ArtifactRenderScopeKind.Application, model.Application.Id)
                : new(ArtifactRenderScopeKind.Slice, model.Application.Modules.Single().Features.Single().Slices.Single(candidate => candidate.Name == slice).Id)));
    }

    // The Scene of a model that authors screens, the way a caller translates it from the same source.
    static SceneApplication? Scene(string source)
    {
        if (!source.Contains("screen ", StringComparison.Ordinal)) return null;
        var syntax = new ScreenplayCompiler().Compile(source);
        Assert.True(syntax.Success, string.Join("; ", syntax.Diagnostics));
        return StageSceneConversion.Visit(syntax.Value);
    }

    protected static Dictionary<string, string> Catalogs(ArtifactRenderPlan plan) => plan.Artifacts
        .Where(artifact => artifact.RelativePath.EndsWith(".json", StringComparison.Ordinal) &&
            (artifact.RelativePath.EndsWith("messages.en.json", StringComparison.Ordinal) ||
             artifact.RelativePath.StartsWith("locales/", StringComparison.Ordinal) ||
             artifact.RelativePath == "localization.json"))
        .ToDictionary(artifact => artifact.RelativePath.Replace('\\', '/'), artifact => Encoding.UTF8.GetString(artifact.Bytes.AsSpan()));

    protected static string Frontend(ArtifactRenderPlan plan, string path) =>
        Encoding.UTF8.GetString(plan.Artifacts.Single(artifact => artifact.RelativePath == path).Bytes.AsSpan());

    protected static string[] Errors(ArtifactRenderPlan plan, string code) =>
        [.. plan.Diagnostics.Where(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Code == code).Select(diagnostic => diagnostic.Message)];
}
