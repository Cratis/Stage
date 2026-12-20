// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Globalization;
using System.Reflection;
using System.Text;
using Cratis.Arc.Validation;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Specifications.Semantic;
using Cratis.Stage.Rendering.Cratis;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_ArcScreenplayRoundTrip.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Cratis.Stage.Specifications;
using FluentValidation;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_CanonicalCorpusConformance;

public class when_executing_condition_arithmetic
{
    static readonly Lazy<(SemanticExecutionPlan Plan, Assembly Assembly)> _fixture = new(() =>
        Load(SemanticModelSerializer.Deserialize(ConditionArithmeticCorpus.V70.EsmBytes.AsSpan())));

    [Theory]
    [InlineData("AtLimit", 40, 1439.5, true)]
    [InlineData("OnePastLimit", 41, 1440.5, false)]
    [InlineData("AfterClosing", 40, 1439, false)]
    public async Task should_agree_on_whole_and_fractional_boundaries(string name, int length, double closing, bool accepted)
    {
        var (plan, assembly) = _fixture.Value;
        var specification = plan.Specifications.Values.Single(candidate => candidate.Name == name);
        var sandbox = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new());
        var result = Assert.Single(sandbox.Results);
        result.Outcome.ShouldEqual(SemanticSpecificationOutcome.Passed);
        result.ExecutionKind.ShouldEqual(accepted ? "Accepted" : "Rejected");

        var command = CreateNamed(assembly, "Reserve", new() { ["Id"] = "room", ["StartMinute"] = 1400, ["LengthMinutes"] = length });
        var read = CreateNamed(assembly, "ClosingById", new() { ["Id"] = "room", ["Minute"] = (decimal)closing });
        (Handle(command, read) is not ValidationResult).ShouldEqual(accepted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task should_reject_overflow_before_appending_any_events(bool requirement)
    {
        var rule = requirement
            ? "validate\n          require start - length <= 0\n        produces Reserved\n          for id"
            : "produces when start - length <= 0\n          Reserved\n            for id";
        var model = round_trip_fixtures.Compile($$"""
            module Scheduling
              feature Hours
                slice StateChange Reserve
                  event Reserved
                  command Reserve
                    id String identifier
                    start Decimal
                    length Decimal
                    {{rule}}
                  specification Overflow
                    when Reserve
                      id = "room"
                      start = -50000000000000000000000000000
                      length = 50000000000000000000000000000
                    then error "Condition arithmetic exceeds the Decimal range."
            """);
        var (plan, assembly) = Load(model);
        var specification = Assert.Single(plan.Specifications.Values);
        var reference = new SemanticSpecificationRunner().Run(plan, specification.Id);
        Assert.IsType<SemanticRejected>(reference.Execution).Category.ShouldEqual(SemanticRejectionCategory.Contract);
        var sandbox = await new SemanticSpecificationExecutor().Run(plan, new([specification.Id]), new());
        var result = Assert.Single(sandbox.Results);
        result.Outcome.ShouldEqual(SemanticSpecificationOutcome.Passed);
        result.Trace!.Facts.ShouldBeEmpty();

        var command = Create(assembly, "Reserve", "room", -50000000000000000000000000000m, 50000000000000000000000000000m);
        if (requirement)
        {
            var validator = (IValidator)Create(assembly, "ReserveValidator");
            var validation = await validator.ValidateAsync(new ValidationContext<object>(command));
            Assert.Single(validation.Errors).CustomState.ShouldEqual("Contract");
        }
        else
        {
            Assert.IsType<ValidationResult>(Handle(command)).Reason.ShouldEqual(ValidationResultReason.MalformedRequest);
        }
    }

    [Fact]
    public void should_reject_a_missing_numeric_concept_as_a_contract_failure()
    {
        var (_, assembly) = Load(round_trip_fixtures.Compile("""
            concept Minutes : Decimal
            module Scheduling
              feature Hours
                slice StateChange Reserve
                  event Reserved
                  command Reserve
                    id String identifier
                    start Minutes
                    length Decimal
                    produces when start + length <= 1440
                      Reserved
                        for id
            """));
        var command = Create(assembly, "Reserve", "room", null!, 1m);
        Assert.IsType<ValidationResult>(Handle(command)).Reason.ShouldEqual(ValidationResultReason.MalformedRequest);
    }

    static object CreateNamed(Assembly assembly, string name, Dictionary<string, object> arguments)
    {
        var constructor = assembly.GetTypes().Single(type => type.Name == name).GetConstructors().Single();
        return constructor.Invoke([.. constructor.GetParameters().Select(parameter => Convert.ChangeType(arguments[parameter.Name!], parameter.ParameterType, CultureInfo.InvariantCulture))]);
    }

    static object Create(Assembly assembly, string name, params object[] arguments) =>
        Activator.CreateInstance(assembly.GetTypes().Single(type => type.Name == name), arguments)!;

    static object Handle(object command, params object[] arguments)
    {
        var result = command.GetType().GetMethod("Handle")!.Invoke(command, arguments)!;
        return result.GetType().GetProperty("Value")!.GetValue(result)!;
    }

    static (SemanticExecutionPlan, Assembly) Load(ExecutableSemanticModel model)
    {
        var execution = SemanticExecutionPlan.Compile(model).Plan;
        var files = CratisRendering.Plan(model, execution, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("ConditionArithmetic", "ConditionArithmetic"));
        Assert.True(files.Success, string.Join(Environment.NewLine, files.Diagnostics));
        return (execution, RenderedOutput.Load(files.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs" && !artifact.RelativePath.StartsWith("Frontend/", StringComparison.Ordinal)).Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()))), clientOnly: true));
    }
}
#endif
