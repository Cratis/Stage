// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Model.Elements;
using Cratis.Scene.Model.Forms;
using Cratis.Scene.Model.Screens;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Api.for_SceneSynthesizer;

public class when_a_qualified_command_reference_is_ambiguous : given.two_slices_sharing_a_command_name
{
    const string Reference = "IssueInvoice.Issue";

    ExternalComponent[] _commands = null!;
    SceneApplication _scene = null!;

    void Establish()
    {
        var content = new Dictionary<string, IReadOnlyList<SceneElement>>
        {
            ["content"] = [Command("Stage:commandForm"), Command("core:action")]
        };
        var screen = new Screen("Desk", "AppShell", content, [new Form("Issue invoice", Reference, null, [], FormGenerationMode.Auto)], []);
        _scene = new SceneApplication([], [], [], [], [], [screen]);
    }

    void Because() => _commands = [.. SceneSynthesizer.Synthesize(_scene, _model).Screens.Single().SlotContent["content"].OfType<ExternalComponent>()];

    [Fact]
    void should_clear_the_form_and_actions_authored_bindings() =>
        _commands.All(command => !command.Properties.ContainsKey("typeName") && !command.Properties.ContainsKey("route")).ShouldBeTrue();

    [Fact]
    void should_mark_both_elements_as_ambiguous() =>
        _commands.Select(command => command.Properties["metadataStatus"] as string).ShouldEqual(["ambiguous", "ambiguous"]);

    [Fact]
    void should_identify_both_command_keys_in_the_refusal() =>
        _commands.Select(command => (string)command.Properties["metadataError"]!).All(error =>
            error.Contains("STAGE-SCREEN-008", StringComparison.Ordinal) &&
            error.Contains("Billing.Sales.IssueInvoice.Issue", StringComparison.Ordinal) &&
            error.Contains("Shipping.Dispatch.IssueInvoice.Issue", StringComparison.Ordinal)).ShouldBeTrue();

    static ExternalComponent Command(string component) => new()
    {
        Id = component,
        Name = component,
        ComponentName = component,
        Properties = new Dictionary<string, object?>
        {
            ["command"] = Reference,
            ["typeName"] = "Stage.Billing.Sales.IssueInvoice.Issue",
            ["route"] = "/api/issue-invoice"
        },
        Slots = new Dictionary<string, IReadOnlyList<SceneElement>>()
    };
}
