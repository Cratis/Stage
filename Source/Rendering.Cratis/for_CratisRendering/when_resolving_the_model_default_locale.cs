// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using Cratis.Screenplay;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisRendering;

public class when_resolving_the_model_default_locale : for_LocalizationCatalogs.given.a_localized_model
{
    static readonly PlanSelection _selection = new([PlanSelectionEntry.Module("Projects")]);
    static readonly CratisPlanOptions _options = new("Projects", "Projects", "Projects");
    string _root = null!;

    void Establish() => _root = Directory.CreateTempSubdirectory("stage-locale").FullName;
    void Destroy() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(null)]
    [InlineData("NB")]
    void should_use_the_catalog_spelling_for_both_generated_runtimes(string? hostDefault)
    {
        const string text = "default locale nb\n" + Source;
        var syntax = new ScreenplayCompiler().Compile(text).Value!;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Projects"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("projects"), "projects", "Projects.play", text);
        var model = new SemanticModelCompiler().Compile("Projects", SemanticDocumentSet.Create([document], catalog)).Value!.Model;
        var profile = CratisRendering.CreateProfile(syntax, "Projects", new("Projects", "Projects"), stringsFiles: CompleteStrings(), defaultLocale: hostDefault);
        var plan = new CratisArtifactRenderPlanner().Plan(new(model, SemanticExecutionPlan.Compile(model).Plan, profile, new(ArtifactRenderScopeKind.Application, model.Application.Id)));

        Assert.True(plan.Success, string.Join(Environment.NewLine, plan.Diagnostics));
        using var localization = JsonDocument.Parse(Frontend(plan, "localization.json"));
        using var settings = JsonDocument.Parse(Frontend(plan, "appsettings.json"));
        localization.RootElement.GetProperty("default").GetString().ShouldEqual("nb");
        settings.RootElement.GetProperty("Cratis").GetProperty("Arc").GetProperty("Localization").GetProperty("DefaultUICulture").GetString().ShouldEqual("nb");
        Frontend(plan, "GeneratedStrings.cs").ShouldContain("DefaultLocale = \"nb\"");
        Catalogs(plan).Where(entry => entry.Key.EndsWith("messages.en.json", StringComparison.Ordinal)).Select(entry => entry.Value).Any(value => value.Contains("Project name is required", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null, false, false, "PLAY1174")]
    [InlineData(null, true, false, "PLAY1174")]
    [InlineData("en", true, false, "PLAY1174")]
    [InlineData("en", true, true, "PLAY1175")]
    void should_return_a_located_refusal_from_the_profile_builder(string? host, bool english, bool norwegian, string code)
    {
        var syntax = new ScreenplayCompiler().Compile("default locale nb\n" + Source).Value!;
        var files = norwegian ? CompleteStrings() : null;
        if (english && files is null) files = new() { ["a.en.strings"] = English };
        var refused = Assert.Throws<ModelDefaultLocaleRefused>(() => CratisRendering.CreateProfile(syntax, "Projects", new("Projects", "Projects"), stringsFiles: files, defaultLocale: host));
        AssertDiagnostic(refused, code);
    }

    [Theory]
    [InlineData(true, true, null, null)]
    [InlineData(false, false, "nb", null)]
    [InlineData(true, false, null, "PLAY1174")]
    [InlineData(false, false, null, "PLAY1174")]
    [InlineData(true, true, "en", "PLAY1175")]
    async Task should_share_source_admission_between_both_planning_entries(bool english, bool norwegian, string? hostDefault, string? expectedCode)
    {
        await File.WriteAllTextAsync(Path.Combine(_root, "A.projects.play"), Source);
        await File.WriteAllTextAsync(Path.Combine(_root, "Z.locale.play"), "\ndefault locale nb\n");
        if (english) await File.WriteAllTextAsync(Path.Combine(_root, "a.en.strings"), English);
        if (norwegian) await File.WriteAllTextAsync(Path.Combine(_root, "z.nb.strings"), Norwegian + "shared.required = \"Påkrevd\"\n");
        var options = hostDefault is null ? _options
            : _options with { Profile = CratisRendering.CreateProfile("Projects", new("Projects", "Projects"), scene: null, stringsFiles: CompleteStrings(), defaultLocale: hostDefault) };
        var direct = await CratisRendering.PlanFrom(new PlaySources(_root, []), _selection, options);
        var load = await SemanticModelLoader.LoadAsync(_root, [], catalogPath: null, applicationName: "Projects");
        Assert.True(load.Success, string.Join(Environment.NewLine, load.Diagnostics));

        // A preloaded plan uses the catalog snapshot, not the later contents on disk.
        if (norwegian) File.Delete(Path.Combine(_root, "z.nb.strings"));
        var preloaded = CratisRendering.PlanFrom(load.Loaded!, _selection, options);
        if (expectedCode is null)
        {
            Assert.True(direct.Success, string.Join(Environment.NewLine, direct.Diagnostics));
            Assert.True(preloaded.Success, string.Join(Environment.NewLine, preloaded.Diagnostics));
            direct.Digest.ShouldEqual(preloaded.Digest);
            direct.Artifacts.Any(artifact => Encoding.UTF8.GetString(artifact.Bytes.AsSpan()).Contains("GeneratedStrings.Resolve", StringComparison.Ordinal)).ShouldBeTrue();
        }
        else
        {
            foreach (var result in new[] { direct, preloaded })
            {
                result.Success.ShouldBeFalse();
                result.Artifacts.ShouldBeEmpty();
                var diagnostic = Assert.Single(result.Diagnostics.Where(item => item.Code == expectedCode));
                diagnostic.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Error);
                Assert.StartsWith("Z.locale.play(2,", diagnostic.Source, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("en")]
    void should_keep_the_legacy_profile_when_the_model_is_silent(string? hostDefault)
    {
        var syntax = new ScreenplayCompiler().Compile(Source).Value!;
        var files = hostDefault is null ? null : CompleteStrings();
        var original = CratisRendering.CreateProfile("Projects", new("Projects", "Projects"), scene: null, stringsFiles: files, defaultLocale: hostDefault);
        var aware = CratisRendering.CreateProfile(syntax, "Projects", new("Projects", "Projects"), stringsFiles: files, defaultLocale: hostDefault);
        aware.Inputs.Select(input => (input.Name, input.Sha256)).ShouldEqual(original.Inputs.Select(input => (input.Name, input.Sha256)));
    }

    static Dictionary<string, string> CompleteStrings() => new()
    {
        ["a.en.strings"] = English,
        ["z.nb.strings"] = Norwegian + "shared.required = \"Påkrevd\"\n"
    };

    static void AssertDiagnostic(ModelDefaultLocaleRefused refusal, string code)
    {
        var diagnostic = Assert.Single(refusal.Diagnostics);
        diagnostic.Code.ShouldEqual(code);
        diagnostic.Severity.ShouldEqual(DiagnosticSeverity.Error);
        diagnostic.Location.Line.ShouldEqual(1);
        diagnostic.Location.Column.ShouldBeGreaterThan(0);
    }
}
