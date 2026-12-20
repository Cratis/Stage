// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay.Diagnostics;
using Cratis.Screenplay.Files;
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Api;
using Cratis.Stage.Contracts;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Api;

internal static class SemanticHostScene
{
    internal static SceneApplication Load(string modelPath, ExecutableSemanticModel model)
    {
        // Scene presentation comes from syntax; the executable model supplies fixed data filters.
        // commands and read models for the default scene come from the already-admitted semantic model.
        var compiler = new PlayFileCompiler();
        var result = Directory.Exists(modelPath) ? compiler.CompileFolder(modelPath).Result : compiler.CompileFile(modelPath).Result;
        if (!result.Success)
        {
            throw new InvalidSemanticModel([.. result.Diagnostics
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                .Select(diagnostic => $"{diagnostic.Location.Path}({diagnostic.Location.Line},{diagnostic.Location.Column}): {diagnostic.Message}")]);
        }

        var syntax = result.Value!;
        var translated = HostScreenDataFilters.Apply(StageSceneConversion.Visit(syntax), model.Application);
        var scene = SceneSynthesizer.Synthesize(translated, model);

        // Stage translates form field choices into command schemas; keep any other Scene admission diagnostics.
        var admitted = new global::Cratis.Scene.Screenplay.ConversionDiagnostics();
        new UiSyntaxAdmission(admitted).VisitApplication(syntax);

        return scene with { ConversionDiagnostics = [.. scene.ConversionDiagnostics, .. admitted.All.Where(diagnostic => diagnostic.Code != UiSyntaxAdmission.PickerDiagnosticCode)] };
    }
}
