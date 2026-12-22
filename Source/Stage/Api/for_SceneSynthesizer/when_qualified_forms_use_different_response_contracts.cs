// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Scene.Model.Elements;
using Cratis.Scene.Model.Screens;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Api.for_SceneSynthesizer;

public class when_qualified_forms_use_different_response_contracts : given.two_slices_sharing_a_command_name
{
    SceneApplication _result = null!;

    void Because()
    {
        var content = new Dictionary<string, IReadOnlyList<SceneElement>>
        {
            ["content"] = [Form("Billing.Sales.IssueInvoice.Issue"), Form("Dispatch.IssueInvoice.Issue")]
        };
        var screen = new Screen("Desk", "AppShell", content, [], [], null);

        _result = SceneSynthesizer.Synthesize(new SceneApplication([], [], [], [], [], [screen]), _model);
    }

    [Theory]
    [InlineData("Billing.Sales.IssueInvoice.Issue", "string")]
    [InlineData("Dispatch.IssueInvoice.Issue", "number")]
    public void should_describe_the_response_of_the_command_the_form_resolves_to(string reference, string kind)
    {
        var form = _result.Screens.Single().SlotContent["content"].OfType<ExternalComponent>().Single(element => element.Id == reference);
        var key = form.Properties.GetValueOrDefault("commandKey") as string ?? (string)form.Properties["command"]!;
        _result.ResponseContracts!["commands"]![key]!["type"]!["kind"]!.GetValue<string>().ShouldEqual(kind);
    }

    static ExternalComponent Form(string reference) => new()
    {
        Id = reference,
        Name = reference,
        ComponentName = "Stage:commandForm",
        Properties = new Dictionary<string, object?> { ["command"] = reference },
        Slots = new Dictionary<string, IReadOnlyList<SceneElement>>()
    };
}
