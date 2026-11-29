// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Execution.for_BodyUnitCompiler;

public class when_compiling_mounted_bodies : Specification
{
    string _directory = null!;
    string Root => Path.Combine(_directory, "eventmodel");
    string Cache => Path.Combine(_directory, "cache");

    void Establish() => _directory = Directory.CreateTempSubdirectory("stage-mounted-").FullName;
    void Destroy() => Directory.Delete(_directory, true);

    [Theory]
    [InlineData("Orders/Billing.play", false)]
    [InlineData("input.play", false)]
    [InlineData("model/Billing.play", false)]
    [InlineData("model/input.play", false)]
    [InlineData("Orders/Billing.play", true)]
    [InlineData("input.play", true)]
    [InlineData("model/Billing.play", true)]
    [InlineData("model/input.play", true)]
    async Task should_locate_the_second_authored_line_at_first_refusal(string display, bool reducer)
    {
        var source = reducer ? Reducer() : validation_body_model.Command("// first line\n            return MissingValue;");
        var path = Path.Combine(Root, display);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, source);
        if (display.StartsWith("model/", StringComparison.Ordinal)) await File.WriteAllTextAsync(Path.Combine(Root, "cratis-sample-data.play"), "concept Seed : String");
        var loaded = await SemanticModelLoader.LoadFromPathAsync(display == "input.play" ? path : Root, null, "Projects");
        var entry = Assert.Single(BodyUnitCompiler.CompileMounted(loaded, Cache).Entries);
        var line = Array.FindIndex(source.Split('\n'), text => text.Contains("MissingValue", StringComparison.Ordinal)) + 1;
        Assert.Equal("STAGE-ESM-019", entry.DiagnosticCode);
        Assert.Contains($"{display}:{line}: ", entry.DiagnosticMessage);
        Assert.Contains("CS0103", entry.DiagnosticMessage);
        Assert.DoesNotContain(Root, entry.DiagnosticMessage);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("unrepresentable")]
    [InlineData("link")]
    [InlineData("virtual")]
    async Task should_emit_the_same_unmapped_unit_if_the_whole_origin_cannot_be_verified(string scenario)
    {
        Directory.CreateDirectory(Root);
        await File.WriteAllTextAsync(Path.Combine(Root, "Billing.play"), validation_body_model.Command("return context.Value > 0;"));
        var other = Path.Combine(Root, scenario == "unrepresentable" ? "Other File.play" : "Other.play");
        await File.WriteAllTextAsync(other, "concept Other : String");
        var loaded = await SemanticModelLoader.LoadFromPathAsync(Root, null, "Projects");
        if (scenario == "missing") File.Delete(other);
        if (scenario == "virtual") loaded = validation_body_model.Load(validation_body_model.Command("return context.Value > 0;"));
        if (scenario == "link")
        {
            var outside = Path.Combine(_directory, "outside.play");
            File.Move(other, outside);
            File.CreateSymbolicLink(other, outside);
        }
        Assert.Null(BodyUnitCompiler.CreateContext(loaded, cacheDirectory: Cache).SourceLines);
        var fallback = Assert.Single(BodyUnitCompiler.CompileMounted(loaded, Cache).Entries);
        Assert.True(fallback.Admitted, fallback.DiagnosticMessage);
        Assert.Equal(fallback.UnitHash, Assert.Single(BodyUnitCompiler.Compile(loaded, Cache).Entries).UnitHash);
    }

    [Fact]
    async Task should_report_the_selected_error_for_every_requirement_of_its_owner()
    {
        var source = validation_body_model.Command("return MissingValue;").Replace("        produces OrderPlaced", "          amount rule Second message \"Second\"\n            ```csharp\n            return true;\n            ```\n        produces OrderPlaced", StringComparison.Ordinal);
        Directory.CreateDirectory(Root);
        await File.WriteAllTextAsync(Path.Combine(Root, "Billing.play"), source);
        var loaded = await SemanticModelLoader.LoadFromPathAsync(Root, null, "Projects");
        var entries = BodyUnitCompiler.CompileMounted(loaded, Cache).Entries;
        Assert.Equal(2, entries.Length);
        var selected = Array.FindIndex(source.Split('\n'), text => text.Contains("MissingValue", StringComparison.Ordinal)) + 1;
        Assert.All(entries, entry => Assert.Contains($"Billing.play:{selected}: ", entry.DiagnosticMessage));
    }

    [Fact]
    async Task should_resolve_only_authored_spans_against_the_retained_tree_and_reuse_the_valid_unit()
    {
        Directory.CreateDirectory(Root);
        var source = Reducer().Replace("return MissingValue; // ", "return new Total(", StringComparison.Ordinal);
        var path = Path.Combine(Root, "Billing.play");
        await File.WriteAllTextAsync(path, source);
        var loaded = await SemanticModelLoader.LoadFromPathAsync(Root, null, "Projects");
        var valid = Assert.Single(BodyUnitCompiler.CompileMounted(loaded, Cache).Entries);
        Assert.True(valid.Admitted, valid.DiagnosticMessage);
        var cached = Assert.Single(BodyUnitCompiler.CompileMounted(loaded, Cache, emitting: () => Assert.Fail("Unexpected emit")).Entries);
        Assert.Equal(valid.UnitHash, cached.UnitHash);
        var context = BodyUnitCompiler.CreateContext(loaded, cacheDirectory: Cache);
        var (descriptor, body, refusal) = BodyUnitAdmission.AdmitReducer(context, Assert.Single(loaded.ImplementationRequirements));
        Assert.Null(refusal);
        var unit = BodyUnitSources.RenderReducer(context, descriptor, body);
        unit.Sources[0] = unit.Sources[0].Replace("return new Total(", "return MissingBody(", StringComparison.Ordinal) + "\nclass Glue { int Get() => MissingGlue; }";
        var compilation = BodyUnitCompiler.ReducerCompilation(context, unit, [.. PureTransitionAdmission.AnalysisReferences(), SemanticGenerationBodyAdmission.FundamentalsReference, SemanticGenerationBodyAdmission.ChronicleReference], "proof");
        var errors = compilation.GetDiagnostics().Where(error => error.Id == "CS0103").ToArray();
        Assert.Equal(2, errors.Length);
        var authored = Assert.Single(errors, error => error.Location.SourceTree!.GetText().ToString(error.Location.SourceSpan) == "MissingBody");
        var glue = Assert.Single(errors, error => error.Location.SourceTree!.GetText().ToString(error.Location.SourceSpan) == "MissingGlue");
        var span = authored.Location.GetMappedLineSpan();
        var resolved = Path.GetFullPath(span.Path, Path.GetDirectoryName(authored.Location.SourceTree!.FilePath)!);
        Assert.Equal(path, resolved);
        Assert.Contains("return new Total(", (await File.ReadAllLinesAsync(resolved))[span.StartLinePosition.Line]);
        Assert.Null(context.WorkerSources!.Resolve(glue));
    }

    static string Reducer() => when_rendering_a_pure_reducer.WithIdentifierConcept(when_rendering_a_pure_reducer.Source)
        .Replace("return new Total(", "// first line\n          return MissingValue; // ", StringComparison.Ordinal);
}
#endif
