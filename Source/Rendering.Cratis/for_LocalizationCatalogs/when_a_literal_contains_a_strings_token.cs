// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_literal_contains_a_strings_token : given.a_localized_model
{
    const string Literal = "Literal $strings.project.name";
    ArtifactRenderPlan _withoutStrings = null!;
    Dictionary<string, string> _catalogs = [];

    void Because()
    {
        var source = Source
            .Replace("message $strings.project.name", $"message \"{Literal}\"", StringComparison.Ordinal)
            .Replace("message $strings.shared.required", "message \"Required\"", StringComparison.Ordinal);
        _withoutStrings = Plan(null, source: source);
        _plan = Plan(Strings(), source: source);
        _catalogs = Catalogs(_plan);
    }

    [Fact]
    void should_render_the_literal_without_english_strings()
    {
        Errors(_withoutStrings, "STAGE-ESM-082").ShouldBeEmpty();
        _withoutStrings.Success.ShouldBeTrue();
        _withoutStrings.Artifacts.Select(artifact => Encoding.UTF8.GetString(artifact.Bytes.AsSpan())).Any(text => text.Contains(Literal, StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Fact]
    void should_not_assign_the_message_to_the_slice_with_the_literal()
    {
        _plan.Success.ShouldBeTrue();
        var shell = JsonSerializer.Deserialize<Dictionary<string, string>>(_catalogs["Shell/messages.en.json"])!;
        shell["app.project.name"].ShouldEqual("Project name is required");
        _catalogs.Keys.Where(path => path.EndsWith("/messages.en.json", StringComparison.Ordinal)).ShouldContainOnly("Shell/messages.en.json");
    }
}
