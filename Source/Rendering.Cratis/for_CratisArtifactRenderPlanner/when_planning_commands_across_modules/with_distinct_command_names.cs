// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_commands_across_modules;

public class with_distinct_command_names : two_modules_declaring_commands
{
    ArtifactRenderPlan _plan = null!;
    string _bindings = null!;
    string _stage = null!;
    string _scene = null!;

    void Establish() => _model = invoice_model.Compile(Source("IssueInvoice", "IssueLabel"));

    void Because()
    {
        _plan = invoice_model.Plan(_model);
        _bindings = Text(_plan, "src/bindings.ts");
        _stage = Text(_plan, "src/stage.ts");
        _scene = Text(_plan, "scene.json");
    }

    [Fact] void should_be_publishable() => _plan.Success.ShouldBeTrue();
    [Fact] void should_register_each_command_under_its_name() => _bindings.ShouldContain("registerCommands({\"IssueInvoice\": __sceneCommand0, \"IssueLabel\": __sceneCommand1});");
    [Fact] void should_route_the_billing_command_by_name() => _stage.ShouldContain("\"IssueInvoice\": new __stageCommand0().route,");
    [Fact] void should_route_the_shipping_command_by_name() => _stage.ShouldContain("\"IssueLabel\": new __stageCommand1().route,");
    [Fact] void should_compose_the_billing_form_by_name() => _scene.ShouldContain("\"command\": \"IssueInvoice\"");
    [Fact] void should_compose_the_shipping_form_by_name() => _scene.ShouldContain("\"command\": \"IssueLabel\"");
}
#endif
