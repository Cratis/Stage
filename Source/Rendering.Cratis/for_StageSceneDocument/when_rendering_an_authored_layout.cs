// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Naming.Imports.for_FrameworkNameCatalog.given;
using Cratis.Stage.Rendering.Cratis.Scene;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_StageSceneDocument;

/// <summary>
/// The scenes the Stage runtime's authored layout spec mounts (Cratis/Stage#1264) are the ones the renderer emits for the authored
/// models beside them, so the browser-level check runs on compiler-produced input.
/// </summary>
public class when_rendering_an_authored_layout : Specification
{
    static readonly string _fixture = Path.Combine(a_restored_scaffold.RepositoryRoot().FullName, "Source", "Frontend", "Runtime", "src", "fixtures", "authored-layouts");

    [Theory]
    [InlineData("rooted-flow")]
    [InlineData("rooted-unarranged")]
    [InlineData("unrooted-flow")]
    [InlineData("rooted-flow-without-primary")]
    [InlineData("rooted-flow-compact-without-primary")]
    [InlineData("rooted-flow-shadowed-overrides")]
    [InlineData("rooted-flow-with-package")]
    [InlineData("rootless-web-beside-rooted-phone")]
    void should_emit_the_scene_used_in_the_runtime_spec(string variant)
    {
        // Keep the browser fixtures compact; every JSON token must still match the emitted runtime scene.
        var rendered = SceneJsonIndentation.Restore(Assert.Single(Plan(variant).Artifacts, artifact => artifact.RelativePath == StageSceneDocument.RelativePath));
        var path = Path.Combine(_fixture, "rendered", $"{variant}.stage-scene.json");
        if (Environment.GetEnvironmentVariable("STAGE_UPDATE_VECTORS") == "1") File.WriteAllBytes(path, [.. rendered.Bytes]);
        Assert.Equal(SHA256.HashData(File.ReadAllBytes(path)), SHA256.HashData(rendered.Bytes.AsSpan()));
    }

    [Theory]
    [InlineData("rooted-flow")]
    [InlineData("rooted-unarranged")]
    [InlineData("unrooted-flow")]
    [InlineData("rooted-flow-shadowed-overrides")]
    void should_not_warn_about_a_layout_that_shows_its_screens(string variant) =>
        Assert.DoesNotContain(Plan(variant).Diagnostics, diagnostic => diagnostic.Code == UndrawnLayouts.DiagnosticCode);

    [Theory]
    [InlineData("rooted-flow-without-primary", "'Workbench'", "unresolved component")]
    [InlineData("rooted-flow-compact-without-primary", "'Workbench'", "width compact, height compact; width compact, height regular")]
    [InlineData("rootless-web-beside-rooted-phone", "'Workbench'", "unresolved component")]
    void should_warn_once_about_the_layout_the_rendered_profile_cannot_show_a_screen_in(string variant, string layout, string consequence)
    {
        var warning = Assert.Single(Plan(variant).Diagnostics, diagnostic => diagnostic.Code == UndrawnLayouts.DiagnosticCode);

        Assert.Equal(ArtifactRenderDiagnosticSeverity.Warning, warning.Severity);
        Assert.Contains(layout, warning.Message, StringComparison.Ordinal);
        Assert.Contains(consequence, warning.Message, StringComparison.Ordinal);
    }

    static ArtifactRenderPlan Plan(string variant)
    {
        var authored = Path.Combine(_fixture, "authored");
        var source = File.ReadAllText(Path.Combine(authored, $"{variant}.layout.play")) + File.ReadAllText(Path.Combine(authored, "Depot.play"));
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Depot"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("depot"), "depot", "Depot.play", source);
        var compilation = new SemanticModelCompiler().Compile("Depot", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics));
        var syntax = new ScreenplayCompiler().Compile(source);
        Assert.True(syntax.Success, string.Join("; ", syntax.Diagnostics));
        var model = compilation.Value!.Model;
        var profile = CratisRendering.CreateProfile(model.Application.Name, new("Depot", "Depot"), StageSceneConversion.Visit(syntax.Value));
        var plan = new CratisArtifactRenderPlanner().Plan(new(model, SemanticExecutionPlan.Compile(model).Plan, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id)));
        Assert.True(plan.Success, string.Join("; ", plan.Diagnostics.Select(diagnostic => diagnostic.Message)));
        return plan;
    }
}
