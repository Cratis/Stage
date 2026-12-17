// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Screenplay.Semantics.Serialization;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSpecificationAdmission;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_rendering_unobservable_event_sources
{
    [Theory]
    [InlineData(null, false, "\"when-append\"")]
    [InlineData(null, true, "\"when-append:1\"")]
    [InlineData("INV-1", false, "_invoiceId")]
    void should_render_givens_and_the_append_on_the_action_or_unclaimed_source(string? appendSource, bool sourceAlreadyStated, string eventSource)
    {
        var input = when_checking_sourceless_event_consumers.Source;
        if (sourceAlreadyStated || appendSource is not null)
        {
            const string stateView = "    slice StateView Totals\n      event PaymentReceived\n        invoiceId String\n        amount Int";
            const string producerAndStateView = """
                    slice StateChange RecordPayment
                      command RecordPayment
                        invoiceId String identifier
                        amount Int
                        produces PaymentReceived
                          for invoiceId
                          invoiceId = invoiceId
                          amount = amount
                      event PaymentReceived
                        invoiceId String
                        amount Int
                    slice StateView Totals
                """;
            input = input.Replace(stateView, producerAndStateView, StringComparison.Ordinal);
        }

        if (sourceAlreadyStated)
        {
            const string withStatedSourceAndAppend = """
                        given PaymentReceived
                          for "when-append"
                          invoiceId = "INV-2"
                          amount = 1
                        when append PaymentReceived
                """;
            input = input.Replace("        when append PaymentReceived", withStatedSourceAndAppend, StringComparison.Ordinal);
        }

        if (appendSource is not null)
        {
            input = input.Replace("        when append PaymentReceived", $"        when append PaymentReceived\n          for \"{appendSource}\"", StringComparison.Ordinal);
        }

        var plan = invoice_model.Plan(invoice_model.Compile(input));
        Assert.True(plan.Success, string.Join('\n', plan.Diagnostics));
        var source = Encoding.UTF8.GetString(plan.Artifacts.Single(artifact => artifact.RelativePath.EndsWith("when_recreate_is_projected.cs", StringComparison.Ordinal)).Bytes.AsSpan());
        Assert.Equal(2, source.Split($"ForEventSource({eventSource})", StringSplitOptions.None).Length - 1);
        if (appendSource is not null) Assert.Contains($"{eventSource} = \"{appendSource}\";", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_plan_the_v27_corpus_without_throwing(bool golden)
    {
        var bytes = golden ? EsmGoldenVectors.Get(27).Bytes : CompositeReadModelKeysCorpus.V27.EsmBytes;
        var model = SemanticModelSerializer.Deserialize(bytes.AsSpan());
        Assert.Null(Record.Exception(() => invoice_model.Plan(model)));
    }

    [Theory]
    [InlineData(false, "RecreateRemovedParts")]
    [InlineData(true, "Recreate")]
    void should_render_the_composite_keyed_recreation(bool golden, string name)
    {
        var bytes = golden ? EsmGoldenVectors.Get(27).Bytes : CompositeReadModelKeysCorpus.V27.EsmBytes;
        var model = SemanticModelSerializer.Deserialize(bytes.AsSpan());
        var slice = SemanticVersionFeatures.Slices(model.Application).Single();
        var specification = slice.Specifications.Single(selected => selected.Name == name);
        var options = new CratisRenderingOptions("Payments", "Payments");
        var context = new SemanticApplicationContext(
            new(model, SemanticExecutionPlan.Compile(model, []).Plan, CratisRendering.CreateProfile(model.Application.Name, options), new(ArtifactRenderScopeKind.Application, model.Application.Id)),
            options);
        var diagnostics = new List<ArtifactRenderDiagnostic>();
        SemanticSpecificationAdmission.Validate(context, slice with { Specifications = [specification] }, diagnostics);
        Assert.Empty(diagnostics);
        Assert.True(SemanticProjectionFactSpecification.TryLower(context, specification, out var lowered));
        var rendered = SemanticReadModelSpecificationRenderer.Render(lowered, specification.ThenReadModels.Single(), context);
        Assert.Contains("ForEventSource(\"when-append\")", rendered.Content, StringComparison.Ordinal);
        Assert.Contains("SingleOrDefault(_scenario.Instances.Values", rendered.Content, StringComparison.Ordinal);
    }
}
