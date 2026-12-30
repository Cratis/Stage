// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text;
using System.Text.Json.Nodes;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_named_sinks.given;
using Cratis.Stage.Rendering.Cratis.Realization;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_external_service_sinks;

public class when_admitting_external_service_metadata : Specification
{
    [Theory]
    [InlineData("unknown-service")]
    [InlineData("upsert-names-a-read-operation")]
    [InlineData("unknown-operation")]
    [InlineData("writes-not-allowed")]
    [InlineData("duplicate-service")]
    [InlineData("duplicate-operation")]
    [InlineData("unknown-protocol")]
    [InlineData("unknown-role")]
    [InlineData("unknown-replay")]
    [InlineData("external-sink-of-graphs")]
    [InlineData("blank-secret-name")]
    [InlineData("blank-managed-identity-scope")]
    [InlineData("noncanonical")]
    public void should_fail_closed_without_artifacts(string fault)
    {
        var compilation = a_model_with_external_service_sinks.Compile(a_model_with_external_service_sinks.Services + a_model_with_external_service_sinks.Source);
        var profile = a_model_with_named_sinks.Profile(compilation);
        var input = profile.Inputs.Single(candidate => candidate.Name == SinksInput.Name);
        var json = Mutate(JsonNode.Parse(input.Bytes.AsSpan())!, fault);
        var bytes = fault == "noncanonical" ? [32, .. input.Bytes] : Encoding.UTF8.GetBytes(json.ToJsonString(new() { WriteIndented = false }));
        var replacement = ArtifactRenderInput.Create(input.Name, input.Version, [.. bytes]);
        var inputs = profile.Inputs.Where(candidate => candidate.Name != input.Name).Append(replacement);
        var plan = new CratisArtifactRenderPlanner().Plan(new(compilation.Model, Screenplay.Semantics.Execution.SemanticExecutionPlan.Compile(compilation.Model, []).Plan!, ArtifactRenderProfile.Create(profile.Target, profile.TargetVersion, profile.Renderer, profile.RendererVersion, [.. inputs]), new(ArtifactRenderScopeKind.Application, compilation.Model.Application.Id)));
        plan.Success.ShouldBeFalse();
        plan.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContain("STAGE-CRATIS-001");
        plan.Artifacts.ShouldBeEmpty();
    }

    static JsonNode Mutate(JsonNode json, string fault)
    {
        var services = json["services"]!.AsArray();
        var sinks = json["sinks"]!.AsArray();
        switch (fault)
        {
            case "unknown-service":
                sinks[0]!["external"]!["service"] = "Elsewhere";
                break;
            case "upsert-names-a-read-operation":
                sinks[0]!["external"]!["upsert"] = "GetCustomer";
                break;
            case "unknown-operation":
                sinks[0]!["external"]!["read"] = "Missing";
                break;
            case "writes-not-allowed":
                services[0]!["allowsWrites"] = false;
                break;
            case "duplicate-service":
                services.Add(JsonNode.Parse(services[0]!.ToJsonString()));
                break;
            case "duplicate-operation":
                services[0]!["operations"]!.AsArray().Add(JsonNode.Parse(services[0]!["operations"]![0]!.ToJsonString()));
                break;
            case "unknown-protocol":
                services[0]!["protocol"] = "soap";
                break;
            case "unknown-role":
                services[0]!["operations"]![0]!["role"] = "patch";
                break;
            case "blank-secret-name":
                services[0]!["operations"]![0]!["secretHeaders"] = JsonNode.Parse("{\"X-Api-Key\":\" \"}");
                break;
            case "blank-managed-identity-scope":
                services[0]!["managedIdentity"] = JsonNode.Parse("{\"scope\":\"\"}");
                break;
            case "unknown-replay":
                sinks[0]!["external"]!["replay"] = "sometimes";
                break;
            case "external-sink-of-graphs":
                sinks[0]!["kind"] = "graphs";
                break;
        }

        return json;
    }
}
#endif
