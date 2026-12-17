// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json.Nodes;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Scene.for_SceneCommandReferences.when_resolving;

public class with_a_cratis_components_command_form : given.two_modules_sharing_a_command_name
{
    JsonNode _screen = null!;

    void Because() => _screen = Resolve(InvoicingScreen(Component("Cratis.Components.commandForm", "Issue")));

    [Fact]
    void should_resolve_the_form_to_its_command() =>
        _screen["slotContent"]!["main"]![0]!["properties"]!["command"]!.GetValue<string>().ShouldEqual(BillingKey);
}
#endif
