// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Scene.Screenplay.Forward;
using Cratis.Screenplay;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Scene.for_StageSceneConversion;

public class when_converting_form_field_choices : Specification
{
    const string Source = """
        module Work
          form ItemForm for Assign
            field owner
              choose from query AllOwners show name
          feature Items
            slice StateChange Assign
              command Assign
                id Uuid identifier
                owner Uuid
                produces Assigned
                  for id
                  owner = owner
              event Assigned
                owner Uuid
            slice StateView Owners
              readmodel OwnerRow
                id Uuid key
                name String
              query AllOwners => OwnerRow[]
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void should_only_carry_authored_choices_even_without_screens(bool chosen)
    {
        var source = chosen ? Source : Source.Replace("      choose from query AllOwners show name", "", StringComparison.Ordinal);
        var syntax = new ScreenplayCompiler().Parse(source).Value!;
        var scene = StageSceneConversion.Visit(syntax);
        var document = new JsonObject();
        CommandFieldChoices.Write(scene.ForRuntime(), document);
        if (!chosen)
        {
            document.ShouldBeEmpty();
            JsonSerializer.Serialize(scene).ShouldEqual(JsonSerializer.Serialize(new ScreenplaySceneVisitor().Visit(syntax)));
            return;
        }

        var choice = document["fieldChoices"]!["Assign"]!["owner"]!;
        choice["query"]!.GetValue<string>().ShouldEqual("AllOwners");
        choice["show"]!.GetValue<string>().ShouldEqual("name");
    }
}
