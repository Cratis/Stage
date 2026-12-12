// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Rendering.Cratis.CodeGeneration;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>Renders the checked arithmetic and contract failure for value-backed command clock offsets.</summary>
internal static class SemanticClockValueOffsetRendering
{
    internal static RenderedFile Render(SemanticApplicationContext context)
    {
        var builder = new CSharpCodeBuilder().Namespace($"{context.RootNamespace}.GeneratedCommands");
        builder.OpenBlock("internal static class CommandClockAmount")
            .OpenBlock("internal static global::System.DateOnly Today(global::System.DateOnly date, decimal? value, int sign, string path)")
            .Line("var amount = Amount(value, path);")
            .Line("if (decimal.Truncate(amount) != amount) throw new InvalidClockAmount(path, \"must be whole for 'today'\");")
            .OpenBlock("try")
            .Line("return date.AddDays(checked((int)amount * sign));")
            .EndBlock()
            .OpenBlock("catch (global::System.Exception error) when (error is global::System.ArgumentOutOfRangeException or global::System.OverflowException)")
            .Line("throw new InvalidClockAmount(path, \"is out of range\");")
            .EndBlock()
            .EndBlock()
            .BlankLine()
            .OpenBlock("internal static global::System.DateTimeOffset Now(global::System.DateTimeOffset instant, decimal? value, int sign, long ticksPerUnit, string path)")
            .Line("var amount = Amount(value, path);")
            .OpenBlock("try")
            .Line("return instant.ToUniversalTime().AddTicks(checked((long)(amount * ticksPerUnit * sign)));")
            .EndBlock()
            .OpenBlock("catch (global::System.Exception error) when (error is global::System.ArgumentOutOfRangeException or global::System.OverflowException)")
            .Line("throw new InvalidClockAmount(path, \"is out of range\");")
            .EndBlock()
            .EndBlock()
            .BlankLine()
            .OpenBlock("static decimal Amount(decimal? value, string path)")
            .Line("if (value is null) throw new InvalidClockAmount(path, \"is null\");")
            .Line("if (value < 0) throw new InvalidClockAmount(path, \"is negative\");")
            .Line("return value.Value;")
            .EndBlock()
            .EndBlock()
            .BlankLine()
            .OpenBlock("internal sealed class InvalidClockAmount(string path, string problem) : global::System.Exception($\"Clock offset '{path}' {problem}.\")")
            .ExpressionMember("internal global::Cratis.Arc.Validation.ValidationResult ToError()", "global::Cratis.Arc.Validation.ValidationResult.Error(Message, reason: global::Cratis.Arc.Validation.ValidationResultReason.MalformedRequest, reasonDetail: \"Stage.ClockOffset\")")
            .ExpressionMember("internal global::FluentValidation.Results.ValidationResult ToValidation()", "new([new global::FluentValidation.Results.ValidationFailure(string.Empty, Message) { ErrorCode = \"Stage.ClockOffset\", CustomState = \"Contract\" }])")
            .EndBlock();
        return new(Path.Combine("GeneratedCommands", "CommandClockAmount.cs"), builder.ToString());
    }

    internal static void RenderValidationOverride(CSharpCodeBuilder builder, SemanticApplicationContext context, string command, IReadOnlyList<string> errors)
    {
        var validation = $"global::FluentValidation.ValidationContext<{command}> validation";
        const string result = "global::FluentValidation.Results.ValidationResult";
        builder.BlankLine()
            .Line("/// <inheritdoc/>")
            .OpenBlock($"public override {result} Validate({validation})")
            .OpenBlock("try")
            .Line("return base.Validate(validation);")
            .EndBlock();
        RenderCatches();
        builder.EndBlock()
            .BlankLine()
            .Line("/// <inheritdoc/>")
            .OpenBlock($"public override async global::System.Threading.Tasks.Task<{result}> ValidateAsync({validation}, global::System.Threading.CancellationToken cancellation = default)")
            .OpenBlock("try")
            .Line("return await base.ValidateAsync(validation, cancellation);")
            .EndBlock();
        RenderCatches();
        builder.EndBlock();

        void RenderCatches()
        {
            foreach (var type in errors)
            {
                builder.OpenBlock($"catch (global::{context.RootNamespace}.GeneratedCommands.{type} error)")
                    .Line("return error.ToValidation();")
                    .EndBlock();
            }
        }
    }
}
