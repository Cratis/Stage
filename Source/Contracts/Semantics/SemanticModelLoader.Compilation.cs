// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Files;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Ui;

namespace Cratis.Stage.Contracts.Semantics;

public static partial class SemanticModelLoader
{
    /// <summary>
    /// The diagnostic code of a free screen a slice adopts that the executable model cannot serve.
    /// </summary>
    internal const string FreeScreenRefusalCode = "STAGE-SCENE-FREE-001";

    // Rendering a refused executable screen could fetch unfiltered rows.
    internal const string ExecutableScreenRefusalCode = "STAGE-ESM-016";

    [GeneratedRegex("""^[ \t]*title[ \t]+(?:"(?:[^"\\\r\n]|\\.)*"|\$strings\.[\w.]+)[ \t]+from[ \t]+data[ \t]+""", RegexOptions.Multiline | RegexOptions.NonBacktracking)]
    private static partial Regex DataBoundTitle { get; }

    [GeneratedRegex(@"^[ \t]*(?:open|item[ \t]+[^\s]+)[ \t]+dialog[ \t]+screen[ \t]+[^\s]", RegexOptions.Multiline | RegexOptions.NonBacktracking)]
    private static partial Regex ScreenDialogOpener { get; }

    internal static SemanticModelLoadResult FinishCompilation(CompilationResult<SemanticCompilation> compiled, ImmutableArray<Diagnostic> attachmentDiagnostics, ReleaseBaselineAssessment baseline, CancellationToken cancellationToken, PhysicalSources? sources = null, bool allowRefusedSpecifications = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var diagnostics = compiled.Diagnostics.Select(diagnostic => new SemanticModelLoadDiagnostic(diagnostic.Code, diagnostic.Message, $"{diagnostic.Location.Path}({diagnostic.Location.Line},{diagnostic.Location.Column})") { Severity = diagnostic.Severity }).ToImmutableArray();
        var executable = Executable(compiled, allowRefusedSpecifications);
        if (executable is null)
        {
            return new(null, [new("STAGE-PLAN-003", "Screenplay compilation failed."), .. diagnostics, .. AttachmentErrors(attachmentDiagnostics, sources)]);
        }

        // Screenplay reports the descriptors of a model with a refused specification beside the refused value, not on the compiled result.
        var typedContextDescriptors = compiled.Value is null ? compiled.SpecificationRefusedTypedContextDescriptors : compiled.TypedContextDescriptors;

        // Screenplay admits fixed filters, title bindings and screen-dialog navigation only in executable screens.
        (executable, var executableScreenRefusals) = WithExecutableScreens(executable);
        if (executableScreenRefusals.Length > 0)
        {
            return new(null, [.. diagnostics, .. executableScreenRefusals.Select(refusal => new SemanticModelLoadDiagnostic(ExecutableScreenRefusalCode, refusal))]);
        }

        var model = executable.Model;

        // A free screen a slice adopts is rendered from the source, so it has to be one the executable model can serve (Cratis/Stage#1150).
        var screenRefusals = FreeScreenRefusals(executable);
        if (screenRefusals.Length > 0)
        {
            return new(null, [.. diagnostics, .. screenRefusals.Select(refusal => new SemanticModelLoadDiagnostic(FreeScreenRefusalCode, refusal))]);
        }

        // Slice-local issues remain attached to the plan so each execution surface can refuse
        // the affected artifact without hiding supported siblings. Structural issues still block.
        var plan = SemanticExecutionPlan.Compile(model, []);
        if (!plan.Success)
        {
            return new(null, [.. diagnostics, .. plan.Issues.Select(issue => new SemanticModelLoadDiagnostic("STAGE-PLAN-004", $"{issue.Artifact}: {issue.Details}"))]);
        }

        var root = sources?.Root;
        var modelAssets = root is null ? ModelAssets.None : ModelAssets.Read(root);
        var syntax = ApplicationRealization.ReadSyntax(executable);
        diagnostics = [.. diagnostics, .. LocalPlanDiagnostics(plan), .. modelAssets.Diagnostics];
        var loaded = new LoadedSemanticModel(model, plan.Plan!)
        {
            SourceOrigin = sources?.OriginFor(executable.Documents),
            SpecificationOrigins = executable.SpecificationOrigins,
            LifecycleExampleOrigins = LifecycleExampleIdentity.Origins(syntax),
            RefusedSpecifications = executable.RefusedSpecifications,
            SemanticIdentities = executable.Documents.IdentityCatalog.Semantics,
            IdentityCatalog = executable.Documents.IdentityCatalog,
            ImplementationRequirements = compiled.ImplementationRequirements,
            TypedContextDescriptors = typedContextDescriptors,
            ImplementationContents = SemanticImplementationBodies.Resolve(executable.Documents, compiled.ImplementationRequirements),
            AttachmentDiagnostics = attachmentDiagnostics,
            ModelAssets = modelAssets,
            ReleaseBaseline = baseline,
            Realization = ApplicationRealization.From(executable, root, syntax),
            LocaleSource = syntax is { DefaultLocale: not null } ? ModelLocaleSource.Capture(syntax, root, cancellationToken) : null,
            PassiveReadModels = executable.PassiveReadModels,
            Diagnostics = diagnostics
        };

        return new(loaded, diagnostics);
    }

    // Screenplay warns about an attachment it cannot read, because a model can compile without it. When compilation fails, the
    // compiler only says that the body is absent, so the reason is reported as an error beside it. A workspace also reports
    // attachments of documents outside the selection, which cannot have caused the failure.
    static IEnumerable<SemanticModelLoadDiagnostic> AttachmentErrors(ImmutableArray<Diagnostic> attachmentDiagnostics, PhysicalSources? sources)
    {
        var selected = sources?.Files.Select(file => Path.GetRelativePath(sources.Root, file).Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
        return attachmentDiagnostics
            .Where(diagnostic => diagnostic.Location.Path is not { } path || selected?.Contains(path) != false)
            .Select(diagnostic => new SemanticModelLoadDiagnostic(diagnostic.Code, diagnostic.Message, $"{diagnostic.Location.Path}({diagnostic.Location.Line},{diagnostic.Location.Column})"));
    }

    static (SemanticCompilation Compilation, ImmutableArray<string> Refusals) WithExecutableScreens(SemanticCompilation compilation)
    {
        // Only sources that might use an opted-in screen feature pay for the second parse.
        if (!compilation.Documents.Documents.Any(document => MayUseExecutableScreens(document.Text)))
        {
            return (compilation, []);
        }

        var texts = compilation.Documents.Documents.ToDictionary(document => document.DisplayPath, document => document.Text, StringComparer.Ordinal);
        var syntax = new PlayFileCompiler(new SourceTextFiles("screen-data-filters", texts), new ScreenplayCompiler()).CompileFolder("screen-data-filters").Result;
        if (!syntax.Success)
        {
            return (compilation, []);
        }

        var result = ExecutableScreens.Admit(syntax.Value!, compilation);
        if (result.Compilation is not { } admitted)
        {
            return (compilation, result.Refusals);
        }

        var screens = admitted.Model.Application.Modules.SelectMany(module => module.Features).SelectMany(SlicesOf).SelectMany(slice => slice.Screens).Concat(admitted.Model.Application.Screens);
        return (screens.Any(UsesExecutableScreenFeature) ? admitted : compilation, []);
    }

    static bool MayUseExecutableScreens(string text) => ScreenDialogOpener.IsMatch(text) ||
        (text.Contains("screen ", StringComparison.Ordinal) &&
            (text.Contains("filter ", StringComparison.Ordinal) || DataBoundTitle.IsMatch(text)));

    static bool UsesExecutableScreenFeature(SemanticScreen screen) => screen.TitleFrom is not null ||
        screen.Data.Any(data => !data.Filters.IsDefaultOrEmpty) ||
        (!screen.Navigation.IsDefaultOrEmpty && screen.Navigation.Any(navigation => navigation.Opens == "screen-dialog"));

    static IEnumerable<SemanticSlice> SlicesOf(SemanticFeature feature) => feature.Slices.Concat(feature.Features.SelectMany(SlicesOf));

    static SemanticCompilation? Executable(CompilationResult<SemanticCompilation> compiled, bool allowRefusedSpecifications) =>
        compiled.Value ?? (allowRefusedSpecifications ? compiled.SpecificationRefusedValue : null);

    /// <summary>
    /// Asks Screenplay's executable screen admission about the free screens the sources adopt, so that a need nobody provides is refused
    /// with the reason admission gives rather than rendered as a screen without data.
    /// </summary>
    /// <param name="compilation">The compiled model and the sources it came from.</param>
    /// <returns>Every reason admission refuses a screen, or none when no slice adopts a free screen or all of them are served.</returns>
    static ImmutableArray<string> FreeScreenRefusals(SemanticCompilation compilation)
    {
        // Only a model whose slices adopt a screen pays for the second parse.
        if (!compilation.Documents.Documents.Any(document => document.Text.Contains("uses screen", StringComparison.Ordinal)))
        {
            return [];
        }

        var texts = compilation.Documents.Documents.ToDictionary(document => document.DisplayPath, document => document.Text, StringComparer.Ordinal);
        var syntax = new PlayFileCompiler(new SourceTextFiles("free-screen-admission", texts), new ScreenplayCompiler()).CompileFolder("free-screen-admission").Result;
        if (!syntax.Success || FreeScreenConverter.Adoptions(syntax.Value!).Count == 0)
        {
            return [];
        }

        return ExecutableScreens.Admit(syntax.Value!, compilation).Refusals;
    }

    static IEnumerable<SemanticModelLoadDiagnostic> LocalPlanDiagnostics(SemanticExecutionPlanCompilation compilation) =>
        compilation.UnselectedIssues.Select(issue => new SemanticModelLoadDiagnostic("STAGE-PLAN-004", $"{issue.Artifact}: {issue.Details}") { Severity = DiagnosticSeverity.Warning });
}
