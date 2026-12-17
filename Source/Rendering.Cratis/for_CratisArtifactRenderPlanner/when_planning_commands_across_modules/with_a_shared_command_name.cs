// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json.Nodes;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_commands_across_modules;

public class with_a_shared_command_name : two_modules_declaring_commands
{
    ArtifactRenderPlan _plan = null!;
    string _bindings = null!;
    string _stage = null!;
    string _scene = null!;
    JsonNode _contracts = null!;

    void Establish() => _model = invoice_model.Compile(Source("Issue", "Issue"));

    void Because()
    {
        _plan = invoice_model.Plan(_model);
        _bindings = Text(_plan, "src/bindings.ts");
        _stage = Text(_plan, "src/stage.ts");
        _scene = Text(_plan, "scene.json");
        _contracts = JsonNode.Parse(Text(_plan, "src/stage-scene.json"))!["responseContracts"]!;
    }

    [Fact] void should_be_publishable() => _plan.Success.ShouldBeTrue();
    [Fact] void should_register_each_command_under_its_own_key() => _bindings.ShouldContain($"registerCommands({{\"{BillingKey}\": __sceneCommand0, \"{ShippingKey}\": __sceneCommand1}});");
    [Fact] void should_not_route_the_bare_name() => _stage.ShouldNotContain("\"Issue\":");

    [Theory]
    [InlineData(BillingKey, 0, "Billing/Invoicing/IssueInvoice")]
    [InlineData(ShippingKey, 1, "Shipping/Dispatching/IssueLabel")]
    void should_bind_and_route_each_key_to_its_own_slice(string key, int alias, string folder)
    {
        _bindings.ShouldContain($"import {{ Issue as __sceneCommand{alias} }} from '../{folder}';");
        _stage.ShouldContain($"import {{ Issue as __stageCommand{alias} }} from '../{folder}';");
        _stage.ShouldContain($"\"{key}\": new __stageCommand{alias}().route,");
        _scene.ShouldContain($"\"command\": \"{key}\"");
    }

    [Theory]
    [InlineData(BillingKey, "description", "carrier")]
    [InlineData(ShippingKey, "carrier", "description")]
    void should_describe_each_command_response_under_its_key(string key, string own, string other)
    {
        _contracts["commands"]!.AsObject().ContainsKey(key).ShouldBeTrue();
        _contracts["commandInputs"]![key]!.AsObject().ContainsKey(own).ShouldBeTrue();
        _contracts["commandInputs"]![key]!.AsObject().ContainsKey(other).ShouldBeFalse();
    }
}
#endif
