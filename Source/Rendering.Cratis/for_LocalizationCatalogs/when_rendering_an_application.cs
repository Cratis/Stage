// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_rendering_an_application : given.a_localized_model
{
    Dictionary<string, string> _catalogs = [];

    void Because()
    {
        _plan = Plan(Strings());
        _catalogs = Catalogs(_plan);
    }

    static Dictionary<string, string> Messages(string json) => JsonSerializer.Deserialize<Dictionary<string, string>>(json)!;

    [Fact] void should_plan_successfully() => _plan.Success.ShouldBeTrue();
    [Fact] void should_emit_exactly_the_catalogs_and_the_policy() => _catalogs.Keys.Order(StringComparer.Ordinal).ShouldContainOnly(["Projects/Registration/RegisterProject/messages.en.json", "Shell/messages.en.json", "locales/nb-NO/common.json", "locales/nb-NO/project.json", "localization.json"]);
    [Fact] void should_put_the_key_one_slice_uses_beside_that_slice() => Messages(_catalogs["Projects/Registration/RegisterProject/messages.en.json"]).ShouldContainOnly(new Dictionary<string, string> { ["app.project.name"] = "Project name is required" });
    [Fact] void should_put_shared_and_unreferenced_keys_in_the_shell_catalog() => Messages(_catalogs["Shell/messages.en.json"]).Keys.Order(StringComparer.Ordinal).ShouldContainOnly(["app.common.title", "app.shared.required"]);
    [Fact] void should_copy_braces_and_apostrophes_unchanged() => _catalogs["Shell/messages.en.json"].ShouldContain("\"app.common.title\": \"It''s '{braces}' for {name}\"");
    [Fact] void should_translate_by_namespace() => Messages(_catalogs["locales/nb-NO/project.json"]).ShouldContainOnly(new Dictionary<string, string> { ["app.project.name"] = "Prosjektnavn er påkrevd" });
    [Fact] void should_copy_translated_braces_and_apostrophes_unchanged() => Messages(_catalogs["locales/nb-NO/common.json"])["app.common.title"].ShouldEqual("Det er '{braces}' for {name}");
    [Fact] void should_declare_the_languages_with_canonical_tags() => JsonSerializer.Deserialize<JsonElement>(_catalogs["localization.json"]).GetProperty("languages").EnumerateArray().Select(language => language.GetString()).ShouldContainOnly(["en", "nb-NO"]);
    [Fact] void should_declare_the_default_language() => JsonSerializer.Deserialize<JsonElement>(_catalogs["localization.json"]).GetProperty("default").GetString().ShouldEqual("en");
    [Fact] void should_keep_the_generated_strings_runtime() => _plan.Artifacts.Select(artifact => artifact.RelativePath).ShouldContain("GeneratedStrings.cs");

    [Fact]
    void should_use_only_arc_to_localize_backend_requests()
    {
        var settings = JsonElement.Parse(Text("appsettings.json")).GetProperty("Cratis").GetProperty("Arc").GetProperty("Localization");
        var policy = JsonElement.Parse(_catalogs["localization.json"]);
        settings.GetProperty("SupportedUICultures").EnumerateArray().Select(language => language.GetString())
            .ShouldContainOnly(policy.GetProperty("languages").EnumerateArray().Select(language => language.GetString()));
        settings.GetProperty("DefaultUICulture").GetString().ShouldEqual(policy.GetProperty("default").GetString());
        settings.TryGetProperty("FormattingCulture", out _).ShouldBeFalse();
        var program = Text("Program.cs");
        program.ShouldNotContain("UseRequestLocalization");
        program.ShouldNotContain("using Microsoft.AspNetCore.Localization;");
        program.ShouldNotContain("using System.Globalization;");
    }

    string Text(string path) => Encoding.UTF8.GetString(_plan.Artifacts.Single(artifact => artifact.RelativePath == path).Bytes.AsSpan());
}
