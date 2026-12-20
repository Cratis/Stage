// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Scaffolding.for_LocalizedComponentsScaffold;

public class when_patching_the_PrimeReact_entry_point : Specification
{
    string _main = string.Empty;

    void Because()
    {
        var request = CratisBackendApplicationScaffoldRequest.Create("Organization").WithPrimeReact();
        var input = new CratisFrontendApplicationScaffold().Create(request).Single(candidate => candidate.Name.EndsWith(":.frontend/main.tsx", StringComparison.Ordinal));
        StringsCatalogInput.TryRead(StringsCatalogInput.Create(new Dictionary<string, string> { ["app.en.strings"] = "title = \"Title\"\n", ["app.sv.strings"] = "title = \"Titel\"\n" }, "en"), out var strings).ShouldBeTrue();
        CratisArtifactRenderInput.TryCreateArtifact(input, out var artifact).ShouldBeTrue();
        _main = Encoding.UTF8.GetString(LocalizedComponentsScaffold.Patch(artifact!, strings).Bytes.AsSpan());
    }

    [Fact] void should_keep_the_prime_provider_outermost() => _main.ShouldContain("<PrimeReactProvider license={primeUiLicense} theme={stageTheme}>\n            <Arc locale={locale}>\n                <StageLocalizedComponents>\n                    <StageSourceProvider source={source}>");
    [Fact] void should_close_the_elements_in_the_order_they_opened() => _main.ShouldContain("</StageSourceProvider>\n                </StageLocalizedComponents>\n            </Arc>\n        </PrimeReactProvider>");
    [Fact] void should_not_mount_the_provider_that_stays_english() => _main.ShouldNotContain("CratisComponentsProvider");
}
