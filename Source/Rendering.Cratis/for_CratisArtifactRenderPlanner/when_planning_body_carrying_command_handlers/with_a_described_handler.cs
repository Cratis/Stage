// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Semantics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_body_carrying_command_handlers;

public class with_a_described_handler
{
    const string GapCode = ArtifactRenderDegradationCodes.UnsupportedConstruct;
    const string ImplementationCode = "STAGE-IMPL-002";
    const string Hint = "Normalize the name";
    const string PossibleSource = handler_model.PossibleSource + "\n          implementation\n            hint \"" + Hint + "\"";
    const string OtherSlice = """
            slice StateChange Cancel
              command CancelOrder
                orderId Uuid identifier
                produces OrderCancelled
                  for orderId
              event OrderCancelled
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
    const string PackageUsings = """
        global using Cratis.Arc.Authorization;
        global using Cratis.Arc.Commands;
        global using Cratis.Arc.Commands.ModelBound;
        global using Cratis.Chronicle.EventSequences;
        global using Cratis.Chronicle.Events;
        """;

    static readonly Lazy<MetadataReference[]> _references = new(() => [.. ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(path => MetadataReference.CreateFromFile(path))]);

    [Theory]
    [InlineData(false, ImplementationGapMode.Refuse)]
    [InlineData(false, ImplementationGapMode.Stub)]
    [InlineData(true, ImplementationGapMode.Refuse)]
    [InlineData(true, ImplementationGapMode.Stub)]
    public void should_render_one_throwing_body_with_degradation_evidence(bool resultV2, ImplementationGapMode mode)
    {
        var request = Request(resultV2 ? PossibleSource : handler_model.Source, mode);
        var plan = handler_model.Plan(request);
        var command = Command(request);

        plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
        plan.Success.ShouldBeTrue();
        var warning = plan.Diagnostics.Single(diagnostic => diagnostic.Code == GapCode);
        warning.Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Warning);
        warning.Artifact.ShouldEqual(command.Id);
        warning.Message.ShouldContain(command.Name);
        warning.Message.ShouldContain(request.ImplementationRequirements.Single().RequirementId);
        var evidence = plan.Degradations.Single();
        evidence.Diagnostic.ShouldEqual(warning);
        var gap = plan.Inventory!.Constructs.Single(construct => construct.Identity == command.Id).Degradations.Single();
        gap.Evidence.ShouldEqual(evidence);
        gap.PlaceholderKind.ShouldEqual(ArtifactRenderPlaceholderKind.ThrowingOperationBody);
        plan.Refusals.ShouldBeEmpty();
        plan.ImplementationGaps.ShouldBeEmpty();
        plan.Artifacts.ShouldNotContain(artifact => Text(artifact).Contains(Hint, StringComparison.Ordinal));
        AssertCompilableThrow(plan.Artifacts.Single(artifact => artifact.Sources.Contains(command.Id)), resultV2);
    }

    [Theory]
    [InlineData(ImplementationGapMode.Refuse)]
    [InlineData(ImplementationGapMode.Stub)]
    public void should_reject_strict_acceptance_without_changing_the_generated_files(ImplementationGapMode mode)
    {
        var request = Request(mode: mode);
        var normal = handler_model.Plan(request with { Profile = Profile(ImplementationGapMode.Refuse) });
        var strict = handler_model.Plan(request with { Profile = Profile(mode, strict: true) });

        strict.Success.ShouldBeFalse();
        strict.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
        strict.CanPublishArtifacts.ShouldBeTrue();
        strict.Diagnostics.Single(diagnostic => diagnostic.Code == GapCode).Severity.ShouldEqual(ArtifactRenderDiagnosticSeverity.Error);
        Assert.Equal(GeneratedFiles(normal), GeneratedFiles(strict));
    }

    [Fact]
    public void should_preserve_the_unaffected_slice_bytes()
    {
        var control = Request("module Orders\n  feature Ordering\n" + OtherSlice);
        var request = Request(handler_model.Source + "\n" + OtherSlice);
        var controlPlan = handler_model.Plan(control);
        var degraded = handler_model.Plan(request);
        controlPlan.Outcome.ShouldEqual(ArtifactRenderOutcome.Rendered);
        degraded.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
        var expected = controlPlan.Artifacts.Single(artifact => artifact.Sources.Contains(Command(control, "CancelOrder").Id));
        var actual = degraded.Artifacts.Single(artifact => artifact.Sources.Contains(Command(request, "CancelOrder").Id));

        actual.Bytes.AsSpan().SequenceEqual(expected.Bytes.AsSpan()).ShouldBeTrue();
    }

    [Theory]
    [InlineData("file", ImplementationCode)]
    [InlineData("language", ImplementationCode)]
    [InlineData("hash", ImplementationCode)]
    [InlineData("content", ImplementationCode)]
    [InlineData("missing", ImplementationCode)]
    [InlineData("duplicate", ImplementationCode)]
    [InlineData("ambiguous", ImplementationCode)]
    [InlineData("role", "STAGE-ESM-019")]
    [InlineData("result version", "STAGE-ESM-019")]
    [InlineData("capability", "STAGE-ESM-019")]
    public void should_refuse_an_invalid_requirement(string change, string code)
    {
        var request = Request();
        var requirement = request.ImplementationRequirements.Single();
        var invalid = change switch
        {
            "file" => request with { ImplementationRequirements = [requirement with { File = "Handler.cs" }] },
            "language" => request with { ImplementationRequirements = [requirement with { Language = "csharp" }] },
            "hash" => request with { ImplementationRequirements = [requirement with { ContentHash = new string('a', 64) }] },
            "content" => request with { ImplementationContents = request.ImplementationContents.Add(requirement.RequirementId, handler_model.Body) },
            "missing" => request with { ImplementationRequirements = [] },
            "duplicate" => request with { ImplementationRequirements = [requirement, requirement] },
            "ambiguous" => request with { ImplementationRequirements = [requirement with { IsAmbiguous = true }] },
            "role" => request with { ImplementationRequirements = [requirement with { Role = SemanticImplementationRole.ValueGeneration }] },
            "result version" => request with { ImplementationRequirements = [requirement with { ResultVersion = 2 }] },
            "capability" => request with { ImplementationRequirements = [requirement with { RequiredCapability = "unsupported" }] },
            _ => throw new ArgumentOutOfRangeException(nameof(change))
        };

        ShouldBeRefused(handler_model.Plan(invalid), code, Command(request).Id);
    }

    [Fact]
    public void should_refuse_a_handler_invoked_by_a_selected_reaction()
    {
        var request = Request(handler_model.Source + "\n" + InvokingSlice);

        ShouldBeRefused(handler_model.Plan(request), ImplementationCode, Command(request).Id);
    }

    [Theory]
    [InlineData("missing destination", "STAGE-ESM-053")]
    [InlineData("unsupported destination", "STAGE-ESM-006")]
    [InlineData("unsupported mapping", "STAGE-ESM-006")]
    [InlineData("nested anonymous authorization", "STAGE-ESM-015")]
    public void should_keep_production_and_safety_refusals(string change, string code)
    {
        var request = Request("policy Guests\n  require anonymous\n" + handler_model.Source);
        var command = Command(request);
        var production = command.Produces.Single();

        // Mutate the compiler-owned fixture to exercise render admission on production shapes
        // that the source binder would otherwise reject or normalize.
        switch (change)
        {
            case "missing destination":
                typeof(SemanticCommand).GetProperty(nameof(SemanticCommand.Destination))!.SetValue(command, null);
                typeof(SemanticProducedEvent).GetProperty(nameof(SemanticProducedEvent.Destination))!.SetValue(production, null);
                break;
            case "unsupported destination":
                typeof(SemanticProducedEvent).GetProperty(nameof(SemanticProducedEvent.Destination))!
                    .SetValue(production, new SemanticValueExpression(new SemanticTextValue("fixed")));
                break;
            case "unsupported mapping":
                var mapping = production.Mappings.Single() with
                {
                    Source = new SemanticEventContextExpression(SemanticEventContextValueKind.Occurred, command.Properties[0].Type)
                };
                typeof(SemanticProducedEvent).GetProperty(nameof(SemanticProducedEvent.Mappings))!.SetValue(production, ImmutableArray.Create(mapping));
                break;
            case "nested anonymous authorization":
                typeof(SemanticCommand).GetProperty(nameof(SemanticCommand.Authorization))!.SetValue(command,
                    new SemanticLogicalAuthorization(new SemanticPolicyReference("Guests"), SemanticLogicalOperator.And, new SemanticPolicyReference("Guests")));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }

        ShouldBeRefused(handler_model.Plan(request), code, command.Id);
    }

    [Fact]
    public void should_diagnose_and_record_a_specification_that_reaches_the_placeholder()
    {
        var request = Request(with_a_body_dependent_specification.Source);
        var specification = request.Model.Application.Modules.Single().Features.Single().Slices.Single().Specifications.Single();
        var plan = handler_model.Plan(request);

        plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Degraded);
        plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == "STAGE-ESM-011" && diagnostic.Artifact == specification.Id);
        plan.Refusals.ShouldContain(refusal => refusal.Artifact == specification.Id && refusal.Codes.Contains("STAGE-ESM-011"));
        plan.Artifacts.ShouldNotContain(artifact => artifact.Sources.Contains(specification.Id));
    }

    internal static ArtifactRenderRequest Request(string source = handler_model.Source, ImplementationGapMode mode = ImplementationGapMode.Refuse)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("HandlerModel"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("orders"), "orders", "Orders.play", source);
        var compilation = new SemanticModelCompiler().Compile("HandlerModel", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var model = compilation.Value.Model;
        return new(model, SemanticExecutionPlan.Compile(model, []).Plan, Profile(mode), new(ArtifactRenderScopeKind.Application, model.Application.Id))
        {
            ImplementationRequirements = compilation.ImplementationRequirements,
            ImplementationContents = SemanticImplementationBodies.Resolve(compilation.Value.Documents, compilation.ImplementationRequirements),
            TypedContextDescriptors = compilation.TypedContextDescriptors,
            IdentityCatalog = compilation.Value.Documents.IdentityCatalog,
            SemanticIdentities = compilation.Value.Documents.IdentityCatalog.Semantics
        };
    }

    static SemanticCommand Command(ArtifactRenderRequest request, string name = "PlaceOrder") =>
        request.Model.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Commands).Single(command => command.Name == name);

    static ArtifactRenderProfile Profile(ImplementationGapMode mode, bool strict = false) =>
        CratisRendering.CreateProfile("HandlerModel", new("HandlerApp", "Orders") { ImplementationGaps = mode, Strict = strict });

    // The reports record the acceptance setting, so only the generated files are independent of strict mode.
    static (string Path, string Sha256)[] GeneratedFiles(ArtifactRenderPlan plan) =>
        [.. plan.Artifacts.Where(artifact => artifact.RelativePath is not (".stage/completeness.json" or "UNSUPPORTED.md")).Select(artifact => (artifact.RelativePath, artifact.Sha256))];

    static string Text(PlannedArtifact artifact) => Encoding.UTF8.GetString(artifact.Bytes.AsSpan());

    static void AssertCompilableThrow(PlannedArtifact artifact, bool resultV2)
    {
        var tree = CSharpSyntaxTree.ParseText(Text(artifact));
        var handler = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == "HandlePlaceOrder");
        (handler.ReturnType is PredefinedTypeSyntax predefined && predefined.Keyword.IsKind(SyntaxKind.VoidKeyword)).ShouldEqual(resultV2);
        var statement = (ThrowStatementSyntax)handler.Body!.Statements.Single();
        var exception = (ObjectCreationExpressionSyntax)statement.Expression!;
        var reason = (LiteralExpressionSyntax)exception.ArgumentList!.Arguments.Single().Expression;
        reason.Token.ValueText.ShouldEqual(GapCode);
        var compilation = CSharpCompilation.Create(
            "DescribedHandler",
            [CSharpSyntaxTree.ParseText(Semantics.SemanticBodyCompilation.ImplicitUsings + PackageUsings), tree],
            _references.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        (compilation.GetSemanticModel(tree).GetTypeInfo(exception).Type?.ToDisplayString() ?? string.Empty).ShouldEqual("System.NotSupportedException");
        using var image = new MemoryStream();
        var emitted = compilation.Emit(image);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
    }

    static void ShouldBeRefused(ArtifactRenderPlan plan, string code, SemanticId owner)
    {
        plan.Outcome.ShouldEqual(ArtifactRenderOutcome.Refused);
        plan.Artifacts.ShouldBeEmpty();
        plan.Diagnostics.ShouldContain(diagnostic => diagnostic.Code == code && diagnostic.Artifact == owner && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
    }
}
