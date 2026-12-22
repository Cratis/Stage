// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Xunit;
using Xunit.Abstractions;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;

[PerFactSpecificationLifecycle]
public class with_a_handler_file_on_disk(ITestOutputHelper output) : Specification
{
    const string HandlerFile = "Handlers/ApplyLateFee.cs";
    const string Body = "return new LateFeeApplied(context.Command.Days * 10);";
    const string Source = """
        module Billing
          feature Fees
            slice StateChange ApplyLateFee
              command ApplyLateFee
                invoiceId String identifier
                days Int
                handler
                  file Handlers/ApplyLateFee.cs
                produces LateFeeApplied
                  for invoiceId
              event LateFeeApplied
                amount Int
        """;

    string _folder = null!;

    string ModelRoot => Path.Combine(_folder, "Model");

    void Establish()
    {
        _folder = Path.Combine(Path.GetTempPath(), $"stage-handler-file-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(ModelRoot, "Handlers"));
    }

    void Destroy() => Directory.Delete(_folder, true);

    [Fact]
    public async Task should_render_the_csharp_body_loaded_from_disk()
    {
        await File.WriteAllTextAsync(Path.Combine(ModelRoot, HandlerFile), Body);
        await WriteSource(HandlerFile);
        var loaded = await SemanticModelLoader.LoadFromPathAsync(ModelRoot, null, "Billing");
        var plan = CratisRendering.Plan(
            loaded.Model,
            loaded.Plan,
            new(ArtifactRenderScopeKind.Application, loaded.Model.Application.Id),
            new("Billing", "Billing"),
            loaded.ImplementationRequirements,
            loaded.ImplementationContents,
            loaded.AttachmentDiagnostics,
            loaded.TypedContextDescriptors);

        plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Rendered);
        plan.Artifacts.ShouldContain(artifact => Encoding.UTF8.GetString(artifact.Bytes.AsSpan()).Contains(Body, StringComparison.Ordinal));
        plan.ImplementationGaps.ShouldBeEmpty();
        plan.Degradations.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HandlerFile, false, "STAGE-PLAN-003")]
    [InlineData("../x.cs", false, "STAGE-PLAN-003")]
    [InlineData(HandlerFile, true, "STAGE-PLAN-001")]
    public async Task should_not_load_a_model_with_an_unavailable_handler_file(string file, bool symlinked, string code)
    {
        if (symlinked)
        {
            var target = Path.Combine(ModelRoot, "Real.cs");
            await File.WriteAllTextAsync(target, Body);
            File.CreateSymbolicLink(Path.Combine(ModelRoot, HandlerFile), target);
        }
        else if (file == "../x.cs")
        {
            await File.WriteAllTextAsync(Path.Combine(_folder, "x.cs"), Body);
        }
        await WriteSource(file);
        var result = await SemanticModelLoader.LoadAsync(ModelRoot, [], null, "Billing");
        foreach (var diagnostic in result.Diagnostics)
        {
            output.WriteLine($"{diagnostic.Severity} {diagnostic.Code} {diagnostic.Source}: {diagnostic.Message}");
        }

        result.Success.ShouldBeFalse();
        result.Loaded.ShouldBeNull();
        result.Errors.ShouldContain(diagnostic => diagnostic.Code == code);
    }

    Task WriteSource(string file) => File.WriteAllTextAsync(Path.Combine(ModelRoot, "Billing.play"), Source.Replace(HandlerFile, file, StringComparison.Ordinal));
}
