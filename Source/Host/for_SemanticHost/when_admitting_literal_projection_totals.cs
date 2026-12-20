// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticHost;

public class when_admitting_literal_projection_totals : given.a_model_path
{
    [Theory]
    [InlineData("add", 1, true)]
    [InlineData("subtract", -1, true)]
    [InlineData("add", 3, false)]
    [InlineData("subtract", 3, false)]
    public async Task should_admit_unit_changes_and_report_other_amounts(string operation, int amount, bool admitted)
    {
        await File.WriteAllTextAsync(_path, $"""
            module Library
              feature Loans
                slice StateChange RecordLoan
                  command RecordLoan
                    id String identifier
                    produces LoanRecorded
                      for id
                  event LoanRecorded
                slice StateView LoanCount
                  readmodel LoanCount
                    id String key
                    activeLoans Int
                  projection LoanCountProjection => LoanCount
                    from LoanRecorded key $eventSourceId
                      {operation} activeLoans by {amount}
            """);
        var issues = new List<StageUnsupportedIssue>();
        var (loaded, _) = await SemanticHost.LoadModel(_path, issues);
        Assert.NotNull(loaded);
        Assert.Empty(issues);
        var plan = loaded.Plan;
        var admission = new SemanticRuntimeAdmission(plan);
        var refusals = SemanticHost.DescribeRefusals(loaded, admission) ?? [];
        Assert.Empty(admission.Blocking);
        var facts = new List<SemanticFact>();
        var append = Substitute.For<IAppendSemanticFacts, ISemanticFactTail>();
        ((ISemanticFactTail)append).Tail().Returns(_ => facts.Count == 0 ? ulong.MaxValue : (ulong)facts.Count - 1);
        append.Append(Arg.Do<IReadOnlyList<SemanticFact>>(facts.AddRange), Arg.Any<SemanticCommandOccurrence>()).Returns(Task.CompletedTask);
        using var runtime = new SemanticRuntime(plan, append);
        var command = plan.Commands.Values.Single();
        var payload = new Dictionary<string, JsonElement> { ["id"] = JsonSerializer.SerializeToElement("branch") };
        var occurrence = new SemanticCommandOccurrence(DateTimeOffset.UnixEpoch, "owner", "Owner", "owner");
        var result = await runtime.Execute(command, payload, new ClaimsPrincipal(), occurrence, false);
        if (!admitted)
        {
            var refusal = Assert.Single(refusals, item => item.Kind == "projection");
            Assert.Equal("LoanCountProjection", refusal.Name);
            var alternative = operation == "add" ? "increment activeLoans" : "decrement activeLoans";
            Assert.Contains(alternative, refusal.Details, StringComparison.Ordinal);
            Assert.Contains(alternative, Assert.IsType<SemanticUnsupported>(result).Details, StringComparison.Ordinal);
            await append.DidNotReceive().Append(Arg.Any<IReadOnlyList<SemanticFact>>(), Arg.Any<SemanticCommandOccurrence>());
            return;
        }

        Assert.Empty(refusals);
        Assert.IsType<SemanticAccepted>(result);
        Assert.IsType<SemanticAccepted>(await runtime.Execute(command, payload, new ClaimsPrincipal(), occurrence, false));
        var readModel = plan.ReadModels.Values.Single();
        var target = readModel.Properties.Single(property => property.Name == "activeLoans");
        var instance = Assert.Single(await runtime.ReadModels(readModel.Id));
        Assert.Equal(2m, Assert.IsType<SemanticNumberValue>(instance.Values.Single(value => value.TargetProperty == target.Id).Value).Value);
    }
}
