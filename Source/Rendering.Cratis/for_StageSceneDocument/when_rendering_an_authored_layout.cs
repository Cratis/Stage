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
    void should_emit_the_scene_used_in_the_runtime_spec(string variant)
    {
        var rendered = Assert.Single(Plan(variant).Artifacts, artifact => artifact.RelativePath == StageSceneDocument.RelativePath);
        var path = Path.Combine(_fixture, "rendered", $"{variant}.stage-scene.json");
        if (Environment.GetEnvironmentVariable("STAGE_UPDATE_VECTORS") == "1") File.WriteAllBytes(path, [.. rendered.Bytes]);
        Assert.Equal(SHA256.HashData(File.ReadAllBytes(path)), SHA256.HashData(rendered.Bytes.AsSpan()));
    }

    [Theory]
    [InlineData("rooted-flow", 0)]
    [InlineData("rooted-unarranged", 0)]
    [InlineData("unrooted-flow", 0)]
    [InlineData("rooted-flow-without-primary", 1)]
    void should_warn_only_about_a_layout_that_hides_its_screens(string variant, int expected)
    {
        var warnings = Plan(variant).Diagnostics.Where(diagnostic => diagnostic.Code == UndrawnLayouts.DiagnosticCode).ToArray();

        Assert.Equal(expected, warnings.Length);
        Assert.All(warnings, warning =>
        {
            Assert.Equal(ArtifactRenderDiagnosticSeverity.Warning, warning.Severity);
            Assert.Contains("'Workbench'", warning.Message, StringComparison.Ordinal);
        });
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
