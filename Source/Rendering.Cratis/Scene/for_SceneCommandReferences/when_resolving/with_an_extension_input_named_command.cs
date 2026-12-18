// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json.Nodes;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Scene.for_SceneCommandReferences.when_resolving;

public class with_an_extension_input_named_command : given.two_modules_sharing_a_command_name
{
    JsonNode _screen = null!;

    void Because() => _screen = Resolve(InvoicingScreen(Component("core:action", "Issue"), Component("acme:audit", "Issue")));

    [Fact] void should_resolve_the_action_to_its_command() => Command(0).ShouldEqual(BillingKey);
    [Fact] void should_leave_the_extension_input_as_authored() => Command(1).ShouldEqual("Issue");

    string Command(int index) => _screen["slotContent"]!["main"]![index]!["properties"]!["command"]!.GetValue<string>();
}
#endif
