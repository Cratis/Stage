// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost;

public class when_loading_required_item_action_inputs : given.a_model_path
{
    JsonElement _action;

    Task Establish() => File.WriteAllTextAsync(_path, """
        concept ItemId : Uuid
        concept MemberId : String
        module Library
          form ReturnItemForm for ReturnItem
            field note label "Note"
          feature Loans
            slice StateChange ReturnItem
              command ReturnItem
                id ItemId identifier
                memberId MemberId
                note String
                produces ItemReturned
                  for id
                  note = note
              event ItemReturned
                note String
            slice StateView MyLoans
              readmodel Loan
                id ItemId key
                name String
                memberId MemberId
              query LoansOfCaller => Loan[]
              screen MyLoans
                data Loan[] via query LoansOfCaller
                table Loan
                  column name label "Item"
                action ReturnItem for item
                  label "Return"
        """);

    async Task Because()
    {
        var issues = new List<StageUnsupportedIssue>();
        var (_, scene) = await SemanticHost.LoadModel(_path, issues);
        Assert.True(scene is not null && issues.Count == 0, string.Join("; ", issues));
        var document = JsonSerializer.SerializeToElement(scene, StageSceneJson.Options);
        var screen = Assert.Single(document.GetProperty("screens").EnumerateArray());
        _action = screen.GetProperty("slotContent").EnumerateObject().SelectMany(slot => slot.Value.EnumerateArray())
            .Single(element => element.TryGetProperty("componentName", out var name) && name.GetString() == "core:action").GetProperty("properties");
    }

    [Fact]
    void should_supply_member_id_from_the_selected_loan() =>
        _action.GetProperty("subjectInputs").GetProperty("memberId").GetProperty("subject").GetString().ShouldEqual("item.memberId");
}
