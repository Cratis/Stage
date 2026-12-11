// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text;
using System.Text.Json.Nodes;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals.given;
using Cratis.Stage.Rendering.Cratis.Realization;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_admitting_rehearsal_metadata : Specification
{
    [Theory]
    [InlineData("malformed")]
    [InlineData("invalid-name")]
    [InlineData("reserved-name")]
    [InlineData("duplicate-name")]
    [InlineData("undeclared-audience")]
    [InlineData("unknown-part")]
    [InlineData("setting-in-undeclared-rehearsal")]
    [InlineData("setting-with-value-and-secret")]
    [InlineData("duplicate-input")]
    [InlineData("wrong-version")]
    [InlineData("noncanonical")]
    public void should_fail_closed_without_artifacts(string fault)
    {
        var compilation = a_model_with_rehearsals.Compile();
        var profile = CratisRendering.WithRehearsals(a_model_with_rehearsals.Profile(compilation), a_model_with_rehearsals.Rehearsals);
        var input = profile.Inputs.Single(candidate => candidate.Name == RehearsalsInput.Name);
        var json = Mutate(JsonNode.Parse(input.Bytes.AsSpan())!, fault);
        var bytes = fault == "malformed" ? "{"u8.ToArray() : Encoding.UTF8.GetBytes(json.ToJsonString(new() { WriteIndented = false }));
        if (fault == "noncanonical") bytes = [32, .. input.Bytes];
        var replacement = ArtifactRenderInput.Create(input.Name, fault == "wrong-version" ? "2" : input.Version, [.. bytes]);
        var inputs = profile.Inputs.Where(candidate => candidate.Name != input.Name).Append(replacement);
        if (fault == "duplicate-input") inputs = inputs.Append(ArtifactRenderInput.Create(input.Name, "2", input.Bytes));
        var plan = a_model_with_rehearsals.Plan(compilation, ArtifactRenderProfile.Create(profile.Target, profile.TargetVersion, profile.Renderer, profile.RendererVersion, [.. inputs]));
        plan.Success.ShouldBeFalse();
        plan.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContain("STAGE-CRATIS-001");
        plan.Artifacts.ShouldBeEmpty();
    }

    // Demo sorts before Staging, so the second rehearsal is the one with a preset.
    static JsonNode Mutate(JsonNode json, string fault)
    {
        var rehearsals = json["rehearsals"]!.AsArray();
        var settings = json["settings"]!.AsArray();
        switch (fault)
        {
            case "invalid-name":
                rehearsals[0]!["name"] = "1Demo";
                break;
            case "reserved-name":
                rehearsals[0]!["name"] = "MAIN";
                break;
            case "duplicate-name":
                rehearsals[0]!["name"] = "STAGING";
                break;
            case "undeclared-audience":
                rehearsals[1]!["grants"] = new JsonArray("Everyone");
                break;
            case "unknown-part":
                rehearsals[1]!["suspends"] = new JsonArray("Payments/Refunds");
                break;
            case "setting-in-undeclared-rehearsal":
                settings[0]!["rehearsal"] = "Sandbox";
                break;
            case "setting-with-value-and-secret":
                settings[0]!["value"] = "visible";
                break;
        }

        return json;
    }
}
#endif
