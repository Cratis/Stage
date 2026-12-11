// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Globalization;
using System.Reflection;
using System.Text;
using Cratis.Arc;
using Cratis.Arc.Validation;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Specifications;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance;

public class when_executing_command_clock_value_offsets
{
    static readonly DateTimeOffset _receipt = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    static readonly Lazy<(SemanticExecutionPlan Plan, Assembly Assembly)> _fixture = new(Load);

    [Theory]
    [InlineData("AtBoundary", true)]
    [InlineData("BeforeBoundary", false)]
    [InlineData("AtCommandBoundary", true)]
    [InlineData("BeforeCommandBoundary", false)]
    public async Task should_agree_at_both_boundaries(string name, bool accepted)
    {
        var (plan, assembly) = _fixture.Value;
        var specification = plan.Specifications.Values.Single(candidate => candidate.Name == name);
        var command = plan.Commands.Values.Single(candidate => candidate.Name == "Schedule");
        var inputs = specification.When!.Values.ToDictionary(value => command.Properties.Single(property => property.Id == value.TargetProperty).Name, value => value.Value);
        var startsAt = DateTimeOffset.Parse(((SemanticTextValue)inputs["startsAt"]).Value, CultureInfo.InvariantCulture);
        var minimum = (int)((SemanticNumberValue)inputs["minimumNotice"]).Value;
        var minutes = ((SemanticNumberValue)specification.GivenEvents.Single().Values.Single().Value).Value;

        var sandbox = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new());
        var result = Assert.Single(sandbox.Results);
        result.Outcome.ShouldEqual(SemanticSpecificationOutcome.Passed);
        result.ExecutionKind.ShouldEqual(accepted ? "Accepted" : "Rejected");
        (Execute(assembly, startsAt, minimum, minutes) is not ValidationResult).ShouldEqual(accepted);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("79228162514264337593543950335")]
    public void should_reject_invalid_protected_amounts_as_malformed_requests(string amount)
    {
        var result = Execute(_fixture.Value.Assembly, _receipt.AddHours(1), 0, decimal.Parse(amount, CultureInfo.InvariantCulture));
        Assert.IsType<ValidationResult>(result).Reason.ShouldEqual(ValidationResultReason.MalformedRequest);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void should_compare_elapsed_offsets_at_tick_precision(int ticks, bool accepted) =>
        (Execute(_fixture.Value.Assembly, _receipt.AddTicks(ticks), 0, 0.000000005m) is not ValidationResult).ShouldEqual(accepted);

    static object Execute(Assembly assembly, DateTimeOffset startsAt, int minimum, decimal minutes)
    {
        var operation = Substitute.For<IOperationContextAccessor>();
        operation.ReceivedAt.Returns(_receipt);
        var command = Create(assembly.GetTypes().Single(type => type.Name == "Schedule"), "notice", startsAt, minimum, minutes);
        var read = Create(assembly.GetTypes().Single(type => type.Name == "NoticeById"), "notice", startsAt, minimum, minutes);
        var result = command.GetType().GetMethod("Handle")!.Invoke(command, [read, operation])!;
        return result.GetType().GetProperty("Value")!.GetValue(result)!;
    }

    static object Create(Type type, string id, DateTimeOffset startsAt, int minimum, decimal minutes) =>
        type.GetConstructors().Single().Invoke([.. type.GetConstructors().Single().GetParameters().Select(parameter => parameter.Name switch
        {
            "Id" => id,
            "StartsAt" => startsAt,
            "MinimumNotice" => Convert.ChangeType(minimum, parameter.ParameterType, CultureInfo.InvariantCulture),
            "Minutes" => minutes,
            _ => throw new InvalidOperationException($"Unexpected parameter {parameter.Name}.")
        })]);

    static (SemanticExecutionPlan, Assembly) Load()
    {
        var model = SemanticModelSerializer.Deserialize(ClockValueOffsetsCorpus.V69.EsmBytes.AsSpan());
        var execution = SemanticExecutionPlan.Compile(model).Plan;
        var files = CratisRendering.Plan(model, execution, new(Cratis.Stage.Contracts.Rendering.ArtifactRenderScopeKind.Application, model.Application.Id), new("ClockValueOffsets", "ClockValueOffsets"));
        Assert.True(files.Success, string.Join(Environment.NewLine, files.Diagnostics));
        return (execution, RenderedOutput.Load(files.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs" && !artifact.RelativePath.StartsWith("Frontend/", StringComparison.Ordinal)).Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))), clientOnly: true));
    }
}
#endif
