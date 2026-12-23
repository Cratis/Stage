// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_degrading_an_owner;

public class with_an_invalid_typed_context_found_in_admission
{
    [Theory]
    [InlineData(ArtifactRefusalMode.RenderAround, ArtifactRenderOutcome.Degraded)]
    [InlineData(ArtifactRefusalMode.Refuse, ArtifactRenderOutcome.Refused)]
    public async Task should_only_render_the_independent_slice_in_render_around_mode(ArtifactRefusalMode mode, ArtifactRenderOutcome outcome)
    {
        var source = "concept OrderAmount : Decimal\n" + when_rendering_a_pure_reducer.Source.Replace("amount Decimal", "amount OrderAmount", StringComparison.Ordinal);
        var loaded = await when_rendering_a_pure_reducer.Load(source);
        var application = loaded.Model.Application;
        var slices = application.Modules.Single().Features.Single().Slices;
        var command = slices.Single(slice => slice.Name == "PlaceOrder").Commands.Single();
        var model = slices.Single(slice => slice.Name == "Totals").ReadModels.Single();
        var descriptor = Assert.Single(loaded.TypedContextDescriptors);
        var definition = Assert.Single(descriptor.Types);
        var changed = descriptor with { Types = [definition with { Name = "WrongAmount" }] };

        var profile = CratisRendering.CreateProfile(application.Name, new("Orders", "Orders"));
        var request = new ArtifactRenderRequest(
            loaded.Model,
            loaded.Plan,
            ArtifactRenderProfile.Create(
                profile.Target,
                profile.TargetVersion,
                profile.Renderer,
                profile.RendererVersion,
                [.. profile.Inputs, RefusalModeInput.Create(mode)]),
            new(ArtifactRenderScopeKind.Application, application.Id))
        {
            ImplementationRequirements = loaded.ImplementationRequirements,
            ImplementationContents = loaded.ImplementationContents,
            AttachmentDiagnostics = loaded.AttachmentDiagnostics,
            TypedContextDescriptors = [changed]
        };

        var plan = new CratisArtifactRenderPlanner().Plan(request);

        Assert.True(plan.Outcome == outcome, $"Expected {outcome} but got {plan.Outcome}: {string.Join("; ", plan.Diagnostics)}");
        if (outcome == ArtifactRenderOutcome.Refused)
        {
            Assert.Empty(plan.Artifacts);
            Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-021" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error);
            return;
        }

        Assert.Contains(plan.Artifacts, artifact => artifact.Sources.Contains(command.Id));
        Assert.DoesNotContain(plan.Artifacts, artifact => artifact.Sources.Contains(model.Id));
        Assert.Contains(plan.Diagnostics, diagnostic => diagnostic.Artifact == model.Id && diagnostic.Code == ArtifactRenderDegradationCodes.UnsupportedConstruct && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Warning);
        Assert.Contains(plan.Degradations, gap => gap.Diagnostic.Artifact == model.Id);
    }
}
#endif
