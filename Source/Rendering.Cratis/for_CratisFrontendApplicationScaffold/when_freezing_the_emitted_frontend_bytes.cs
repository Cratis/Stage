// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.given;
using Cratis.Stage.Rendering.Cratis.for_CratisFrontendApplicationScaffold.given;
using Cratis.Stage.Rendering.Cratis.Scaffolding;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisFrontendApplicationScaffold;

public class when_freezing_the_emitted_frontend_bytes : a_current_frontend_scaffold
{
    string _digest = null!;
    string _beforeLocalization = null!;
    string _beforeCustomizations = null!;

    void Because()
    {
        _first = new CratisFrontendApplicationScaffold().Create(_request.WithPrimeReact());
        _digest = Digest(Text);
        _beforeCustomizations = Digest(input => CustomizationsHook.Restore(PathOf(input), Text(input)));
        _beforeLocalization = Digest(input => ArcLocalizedFrontend.Restore(PathOf(input), Text(input)));
    }

    string Digest(Func<ArtifactRenderInput, string> text)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        foreach (var input in _first)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(input.Name));
            hash.AppendData(Encoding.UTF8.GetBytes(FrozenScaffoldPins.Normalize(PathOf(input), RestoreThemeImport(text(input)))));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    // Re-frozen for Cratis/Stage#1242: the shell mounts an Arc locale, generates the catalog loaders and type checks the catalogs.
    // Re-frozen for Cratis/Stage#1266: main.tsx discovers and applies the optional frontend customization hook.
    [Fact] void should_freeze_the_complete_frontend_shell_independently_of_package_releases() => _digest.ShouldEqual("7934b8d8c648d71c0e9e6028c7c69689a81cf780b951ef14481577da4215cb13");
    [Fact] void should_change_only_the_customizations_hook_from_the_previous_frozen_shell() => _beforeCustomizations.ShouldEqual("e42935802e3673d7396344cc74cb1a54ed86ad2db8644941d316f59677a639f7");
    [Fact] void should_change_only_the_arc_localization_from_the_previous_frozen_shell() => _beforeLocalization.ShouldEqual("ef95b1d07b2ba132e3e9a78a078986591a03e3a334602ec029b5f39c91ccd2be");

    [Fact]
    void should_preserve_the_previous_entry_point_bytes_except_for_the_optional_stage_import() =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(PreviousFrontendEntryPoint.Restore(".frontend/main.tsx", RestoreThemeImport(Content(".frontend/main.tsx")))))).ShouldEqual("f1be33ab4c4b17540e101e671276f76ac33b0b9f79f1cd536f2f1cf5eb235d65");

    // The only source delta allowed for an explicit PrimeReact scaffold: the theme and the library live behind the opt-in
    // entry, and the library is registered with the runtime before render.
    static string RestoreThemeImport(string text) => text
        .Replace("    registerStageLibrary,\n", string.Empty, StringComparison.Ordinal)
        .Replace("    staticStageSource,\n", "    staticStageSource,\n    stageTheme,\n", StringComparison.Ordinal)
        .Replace("import { primeReactLibrary, stageTheme } from '@cratis/stage.runtime/primereact';\n", string.Empty, StringComparison.Ordinal)
        .Replace("registerStageLibrary('PrimeReact', primeReactLibrary);\n\n", string.Empty, StringComparison.Ordinal);
}
