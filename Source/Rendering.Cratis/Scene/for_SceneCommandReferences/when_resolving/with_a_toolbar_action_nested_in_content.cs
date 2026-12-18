// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json.Nodes;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Scene.for_SceneCommandReferences.when_resolving;

public class with_a_toolbar_action_nested_in_content : given.two_modules_sharing_a_command_name
{
    JsonNode _screen = null!;

    // Scene 6.7 emits a toolbar as a core:outletItems element whose items are outlet actions; here it sits in a panel's content.
    void Because() => _screen = Resolve(InvoicingScreen(new JsonObject
    {
        ["componentName"] = "core:panel",
        ["content"] = new JsonObject
        {
            ["componentName"] = "core:outletItems",
            ["properties"] = new JsonObject { ["items"] = new JsonArray(new JsonObject { ["id"] = "issue", ["kind"] = "Action", ["command"] = "Issue" }) }
        }
    }));

    [Fact]
    void should_resolve_the_toolbar_action_to_its_command() =>
        _screen["slotContent"]!["main"]![0]!["content"]!["properties"]!["items"]![0]!["command"]!.GetValue<string>().ShouldEqual(BillingKey);
}
#endif
