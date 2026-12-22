// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;

public class with_a_foreign_handler_body
{
    const string Sentinel = "foreign-handler-sentinel";
    const string Body = "return ['" + Sentinel + "']";
    const string Mismatch = ArtifactRenderDegradationCodes.InlineMismatch;
    const string OtherSlice = """
            slice StateChange Cancel
              command CancelOrder
                orderId Uuid identifier
                name String
                handler
                  implementation
                    hint "Describe the cancellation"
                produces OrderCancelled
                  for orderId
              event OrderCancelled
                name String
        """;

    const string InvokingSlice = """
            slice Automation Retries
              event RetryRequested
                orderId Uuid
                name String
              reaction Retry
                when RetryRequested
                  invokes PlaceOrder
                    orderId = orderId
                    name = name
        """;

    const string DestinationlessSource = """
        module Orders
          feature Ordering
            slice StateChange Place
              command PlaceOrder
                orderId Uuid identifier
                name String
                handler
                  implementation
                    hint "Normalize the name"
                produces OrderPlaced
                  name = name
              event OrderPlaced
                name String
        """;

    const string PinnedPackageUsings = """
        global using Cratis.Arc.Authorization;
        global using Cratis.Arc.Commands;
        global using Cratis.Arc.Commands.ModelBound;
        global using Cratis.Chronicle.EventSequences;
        global using Cratis.Chronicle.Events;
        """;

    static readonly Lazy<MetadataReference[]> References = new(() => [.. ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(path => MetadataReference.CreateFromFile(path))]);

    [Theory]
    [InlineData(null, false)]
    [InlineData("Handlers/apply_late_fee.py", false)]
    [InlineData(null, true)]
    public void should_record_one_degradation_on_the_command(string? file, bool resultV2)
    {
        var request = Request(file, resultV2);
        var plan = handler_model.Plan(request);
        var command = Handler(request);

        plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
        var warning = plan.Diagnostics.Single(diagnostic => diagnostic.Code == Mismatch);
        warning.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Warning);
        warning.Artifact.ShouldEqual(command.Id);
        var evidence = plan.Degradations.Single();
        evidence.Diagnostic.ShouldEqual(warning);
        var gap = plan.Inventory!.Constructs.Single(construct => construct.Identity == command.Id).Degradations.Single();
        gap.Evidence.ShouldEqual(evidence);
        gap.PlaceholderKind.ShouldEqual(ArtifactRenderPlaceholderKind.ThrowingOperationBody);
        plan.ImplementationGaps.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("Handlers/apply_late_fee.py", false)]
    [InlineData(null, true)]
    public void should_emit_a_compilable_throw_instead_of_the_foreign_text(string? file, bool resultV2)
    {
        var request = Request(file, resultV2);
        var plan = handler_model.Plan(request);
        var source = Text(plan.Artifacts.Single(artifact => artifact.Sources.Contains(Handler(request).Id)));

        source.ShouldContain("throw new NotSupportedException(\"STAGE-DEGRADE-003\");");
        plan.Artifacts.ShouldNotContain(artifact => Text(artifact).Contains(Sentinel, StringComparison.Ordinal));
        var compilation = CSharpCompilation.Create(
            "ForeignHandler",
            [CSharpSyntaxTree.ParseText(Semantics.SemanticBodyCompilation.ImplicitUsings + PinnedPackageUsings), CSharpSyntaxTree.ParseText(source)],
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        var emitted = compilation.Emit(image);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
    }

    [Fact]
    public void should_preserve_the_bytes_of_an_unaffected_slice()
    {
        const string otherBody = "return new OrderCancelled(context.Command.Name);";
        var otherOnly = handler_model.Request(otherBody, "module Orders\n  feature Ordering\n" + OtherSlice);
        var both = handler_model.Request(source: handler_model.Source + "\n" + OtherSlice,
            bodies: new Dictionary<string, string> { ["PlaceOrder"] = Body, ["CancelOrder"] = otherBody });
        both = both with
        {
            ImplementationRequirements = [.. both.ImplementationRequirements.Select(requirement =>
            requirement.RequirementId == Handler(both, "PlaceOrder").Handler!.RequirementId ? requirement with { Language = "python" } : requirement)]
        };

        var control = handler_model.Plan(otherOnly);
        var degraded = handler_model.Plan(both);
        control.Outcome.ShouldEqual(ArtifactRenderOutcome.Rendered);
        degraded.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
        var expected = control.Artifacts.Single(artifact => artifact.Sources.Contains(Handler(otherOnly).Id));
        var actual = degraded.Artifacts.Single(artifact => artifact.Sources.Contains(Handler(both, "CancelOrder").Id));
        actual.Bytes.AsSpan().SequenceEqual(expected.Bytes.AsSpan()).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Handlers/apply_late_fee.py")]
    public void should_reject_acceptance_in_strict_mode_without_blocking_safe_publication(string? file)
    {
        var request = Request(file);
        var plan = handler_model.Plan(request with { Profile = CratisRendering.CreateProfile("HandlerModel", new("HandlerApp", "Orders") { Strict = true }) });

        plan.Success.ShouldBeFalse();
        plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
        plan.CanPublishArtifacts.ShouldBeTrue();
        plan.Diagnostics.Single(diagnostic => diagnostic.Code == Mismatch).Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData(false, "STAGE-ESM-020")]
    [InlineData(true, "STAGE-ESM-056")]
    public void should_refuse_foreign_text_that_cannot_be_verified(bool changed, string code)
    {
        var request = Request();
        var contents = request.ImplementationContents;
        var key = contents.Keys.Single();
        var plan = handler_model.Plan(request with { ImplementationContents = changed ? contents.SetItem(key, "different body") : contents.Remove(key) });

        ShouldBeRefused(plan, code);
    }

    [Fact]
    public void should_refuse_a_handler_with_an_invalid_destination()
    {
        var request = Foreign(handler_model.Request(Body, DestinationlessSource));
        ShouldBeRefused(handler_model.Plan(request), "STAGE-ESM-053");
    }

    [Fact]
    public void should_refuse_a_handler_invoked_by_a_selected_reaction()
    {
        var request = Foreign(handler_model.Request(Body, handler_model.Source + "\n" + InvokingSlice));
        ShouldBeRefused(handler_model.Plan(request), "STAGE-IMPL-LANGUAGE");
    }

    [Fact]
    public void should_skip_a_specification_that_invokes_the_degraded_command()
    {
        var controlRequest = handler_model.Request(source: with_a_body_dependent_specification.Source);
        var specification = controlRequest.Model.Application.Modules.Single().Features.Single().Slices.Single().Specifications.Single();
        var control = handler_model.Plan(controlRequest);
        var degraded = handler_model.Plan(Foreign(handler_model.Request(Body, with_a_body_dependent_specification.Source)));

        control.Artifacts.ShouldContain(artifact => artifact.Sources.Contains(specification.Id));
        degraded.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
        var skipped = degraded.Diagnostics.Single(diagnostic => diagnostic.Code == "STAGE-ESM-011");
        skipped.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Warning);
        skipped.Artifact.ShouldEqual(specification.Id);
        degraded.Refusals.ShouldContain(refusal => refusal.Artifact == skipped.Artifact && refusal.Codes.Contains(skipped.Code));
        degraded.Artifacts.ShouldNotContain(artifact => artifact.Sources.Contains(specification.Id));
    }

    static ArtifactRenderRequest Request(string? file = null, bool resultV2 = false) =>
        Foreign(resultV2 ? PossibleRequest() : handler_model.Request(Body, retainIdentities: true), file);

    static ArtifactRenderRequest PossibleRequest()
    {
        const string applicationName = "HandlerModel";
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create(applicationName));
        var source = $"{handler_model.PossibleSource}\n          ```csharp\n          {Body}\n          ```\n";
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("orders"), "orders", "Orders.play", source);
        var compilation = new SemanticModelCompiler().Compile(applicationName, SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var model = compilation.Value.Model;
        return new(
            model,
            SemanticExecutionPlan.Compile(model).Plan,
            CratisRendering.CreateProfile(applicationName, new("HandlerApp", "Orders")),
            new(ArtifactRenderScopeKind.Application, model.Application.Id))
        {
            ImplementationRequirements = compilation.ImplementationRequirements,
            ImplementationContents = SemanticImplementationBodies.Resolve(compilation.Value.Documents, compilation.ImplementationRequirements),
            TypedContextDescriptors = compilation.TypedContextDescriptors,
            IdentityCatalog = compilation.Value.Documents.IdentityCatalog
        };
    }

    static ArtifactRenderRequest Foreign(ArtifactRenderRequest request, string? file = null) =>
        request with { ImplementationRequirements = [request.ImplementationRequirements.Single() with { Language = "python", File = file }] };

    static SemanticCommand Handler(ArtifactRenderRequest request, string? name = null) => request.Model.Application.Modules.Single().Features.Single().Slices
        .SelectMany(slice => slice.Commands).Single(command => command.Handler is not null && (name is null || command.Name == name));

    static string Text(PlannedArtifact artifact) => Encoding.UTF8.GetString(artifact.Bytes.AsSpan());

    static void ShouldBeRefused(ArtifactRenderPlan plan, string code)
    {
        plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Refused);
        plan.Artifacts.ShouldBeEmpty();
        plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == code && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
    }
}
