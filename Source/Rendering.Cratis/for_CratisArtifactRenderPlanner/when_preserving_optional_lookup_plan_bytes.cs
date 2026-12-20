// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.given;
using Cratis.Stage.Rendering.Cratis.for_CratisFrontendApplicationScaffold.given;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticSpecificationArtifactRenderer.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

public class when_preserving_optional_lookup_plan_bytes : Specification
{
    ArtifactRenderPlan _plan = null!;
    ExecutableSemanticModel _model = null!;

    void Because()
    {
        var source = a_validated_query_key_model.Source.Replace("      query InvoicesById => observable InvoiceSummary[]\n        by invoiceId InvoiceId\n", string.Empty, StringComparison.Ordinal);
        _model = invoice_model.Compile(source);
        _model.Application.EventSources.ShouldBeEmpty();
        _plan = invoice_model.Plan(_model);
    }

    [Fact] void should_admit_the_lookup_only_application() => _plan.Success.ShouldBeTrue();

    // Re-frozen for Cratis/Stage#1384: preserve the authored projection name in an explicit projection class.
    // Re-frozen for #656: generated Scene layouts are empty and screen layout names defer to the blueprint.
    // Re-frozen for Cratis/Stage#707: the default scaffold no longer installs or configures PrimeReact (package.json Prime deps, main.tsx
    // provider/theme/licence, vite styledPrimeReact/licence, primeicons) and pins Scene 4.80.2 and Components 4.34.0.
    // Re-frozen for #437: only the Matching package pin and host reference are added.
    // Re-frozen for Cratis/Stage#816 and Cratis/Stage#757: only src/bindings.ts command imports and the package.json fundamentals resolution change.
    // Re-frozen for #660: the only artifact-byte delta in all four views is CratisReadProtection=On in Directory.Build.props.
    // Re-frozen for #741 (.gitignore gains .yarn/), #874 (Debug Chronicle.Testing telemetry dependency) and #734 (.yarnrc.yml preapproves @cratis/* packages).
    // The attribution spec below restores both prior full-plan digests without changing any model or emitted C#.
    // Re-frozen for Cratis/Stage#120 merged with train 10: authentication artifacts and host wiring on top of the train 10 output.
    // Re-frozen for #937: only Directory.Packages.props pins Pkcs to 10.0.14 and documents Xml runtime servicing.
    // Re-frozen for Cratis/Stage#967: the scaffold emits Choreography hosting and registers Chronicle telemetry options.
    // Re-frozen for Cratis/Stage#970: only Program.cs gains the Diagnostics import and defaults event-source id tracing to Omitted.
    [Fact] void should_confine_changes_to_common_and_using_placement() => FrozenScaffoldPins.Digest(_plan, Legacy(QualifiedCommonOutput.Restore(_plan, () => invoice_model.Plan(_model)))).ShouldEqual("9fbeb9aee4f19a558af9e0139d98c67f6bb48bcc5776cded3bc2d123ffd65314");

    // Re-frozen for #424: generated C# uses short type names and using directives; the qualified restore above still matches.
    // Re-frozen for Cratis/Stage#816 and Cratis/Stage#757: only src/bindings.ts command imports and the package.json fundamentals resolution change.
    [Fact] void should_preserve_every_planned_artifact_byte_without_event_sources() => FrozenScaffoldPins.Digest(_plan, Legacy(_plan.Artifacts)).ShouldEqual("e9231769e264c0c2c6790a43d7f6d3cc8dc977578eebd1e6126dd95fbeda69f5");

    // Re-frozen when the license header became the caller's choice and specifications moved into the application project.
    // Re-frozen for #424: generated C# uses short type names and using directives.
    // Re-frozen for Cratis/Stage#816 (aliased Scene command imports in src/bindings.ts) and Cratis/Stage#757 (fundamentals resolution in package.json).
    // Re-frozen for Cratis/Stage#120 merged with train 10: authentication artifacts and host wiring on top of the train 10 output.
    // Re-frozen for Arc#3975 together with main's DiagnosticSource 11 and proxy-generator runtime wiring.
    // Re-frozen for Cratis/Stage#1242: Screenplay 7.2.0 pins and the localization catalog exclusion in the application project.
    // Re-frozen for Cratis/Stage#1242 review: narrow the application project localization catalog exclusion.
    // Re-frozen for Cratis/Stage#1242: the frontend shell mounts an Arc locale and src/stage.ts no longer carries the strings.
    // Re-frozen for Cratis/Stage#1266: only main.tsx adds the optional frontend customization hook.
    // Re-frozen for Cratis/Stage#1266: only README.md documents the local settings file and Development run command.
    // Re-frozen for Cratis/Stage#1279: indented scene JSON
    // Re-frozen for Cratis/Stage#995: only Program.cs gains a terminal 404 for /.cratis/on-behalf before the SPA fallback.
    [Fact] void should_emit_the_frozen_plan_bytes() => FrozenScaffoldPins.Digest(_plan).ShouldEqual("34b5da9a66b991481979fc6737ac8eb29088eb4a754a0c2da51c27342a662175");
    [Fact] void should_change_only_the_on_behalf_reservation_from_the_previous_frozen_plan() => FrozenScaffoldPins.Digest(_plan, _plan.Artifacts.Select(OnBehalfReservation.Restore)).ShouldEqual("8273fc523241f83ad52ddff69d263dbca2318774010cf9de6298028cb1a09c69");
    [Fact] void should_change_only_the_local_settings_instructions_from_the_previous_frozen_plan() => FrozenScaffoldPins.Digest(_plan, _plan.Artifacts.Select(OnBehalfReservation.Restore).Select(SceneJsonIndentation.Restore).Select(LocalSettingsReadme.Restore)).ShouldEqual("613c6c374fbd0c8eca0bdb22ff15a0361521d3571c7e3d56a0b06d2c7ebc1880");
    [Fact] void should_change_only_the_customizations_hook_from_the_previous_frozen_plan() => FrozenScaffoldPins.Digest(_plan, _plan.Artifacts.Select(OnBehalfReservation.Restore).Select(LocalSettingsReadme.Restore).Select(CustomizationsHook.Restore)).ShouldEqual("caebea22982a035a8246b811fa760a5a4a62c3f21130f009279c7befa888c6a1");
    [Fact] void should_change_only_scene_indentation() => FrozenScaffoldPins.Digest(_plan, _plan.Artifacts.Select(OnBehalfReservation.Restore).Select(SceneJsonIndentation.Restore)).ShouldEqual("e62a1b3e36bb104094c91184f86f19b0849808c7c829ab0223078c5a5ab30d6a");
    [Fact] void should_recover_the_previous_frozen_plan_after_restoring_both_changes() => FrozenScaffoldPins.Digest(_plan, _plan.Artifacts.Select(OnBehalfReservation.Restore).Select(SceneJsonIndentation.Restore).Select(LocalSettingsReadme.Restore).Select(CustomizationsHook.Restore)).ShouldEqual("9dd61bfbf0a07aaaec7d944dfe0da6a1243e2e72ea300662576c20da26e09e8a");
    [Fact] void should_change_only_concept_query_arguments_runtime_pins_slice_sources_and_optional_stage_import_from_the_previous_frozen_plan() => PreviousRealizationDigest().ShouldEqual("97ce2a5a478607b59f0b6bea33d27b641631b4ca677d40773f374ce4c8f0377f");

    [Fact]
    void should_attribute_the_frozen_plan_changes_to_yarn_cache_yarn_preapproval_and_debug_telemetry()
    {
        var beforeTelemetry = _plan.Artifacts.Select(OnBehalfReservation.Restore).Select(artifact => artifact.RelativePath == "Directory.Packages.props" || artifact.RelativePath == "InvoiceApp.csproj"
            ? PlannedArtifact.CreateText(
                artifact.RelativePath,
                string.Join('\n', Encoding.UTF8.GetString(artifact.Bytes.AsSpan()).Split('\n')
                    .Where(line => !line.Contains("Microsoft.Extensions.Telemetry.Abstractions", StringComparison.Ordinal))),
                artifact.Sources)
            : artifact)

            // Cratis/Stage#1242 only adds the localization catalog exclusion to the application project.
            .Select(artifact => LocalizationCatalogContent.Restore(artifact, "InvoiceApp")).ToImmutableArray();
        beforeTelemetry.Where(artifact => OnBehalfReservation.Restore(_plan.Artifacts.Single(current => current.RelativePath == artifact.RelativePath)).Sha256 != artifact.Sha256)
            .Select(artifact => artifact.RelativePath).ShouldContainOnly("Directory.Packages.props", "InvoiceApp.csproj");

        // Undo only the exact Arc#3975 Program.cs order change when proving these older telemetry/Yarn-only boundaries.
        // Cratis/Stage#1242 also hands the strings to Arc's localization; restore those frontend edits with it.
        FrozenScaffoldPins.Digest(_plan, beforeTelemetry.Select(SceneJsonIndentation.Restore).Select(LocalSettingsReadme.Restore).Select(artifact => ArcLocalizedFrontend.Restore(AvailabilityRegistrationOrder.Restore(artifact, "Invoices")))).ShouldEqual("6f388cf23570d072641dee68d21d59f30b73c9483033c5086543d05bc5d431f2");
        var beforeYarn = beforeTelemetry.Select(artifact => artifact.RelativePath == ".gitignore"
            ? PlannedArtifact.CreateText(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan()).Replace(".yarn/\n", string.Empty, StringComparison.Ordinal), artifact.Sources)
            : artifact).ToImmutableArray();
        FrozenScaffoldPins.Digest(_plan, beforeYarn.Select(SceneJsonIndentation.Restore).Select(LocalSettingsReadme.Restore).Select(artifact => ArcLocalizedFrontend.Restore(AvailabilityRegistrationOrder.Restore(artifact, "Invoices")))).ShouldEqual("aa293e9f522e41b2e9e21765878a1782416af32ebeb853d55e6e5495f0ac18d5");
    }

    string PreviousRealizationDigest() => ArtifactRenderPlan.ComputeDigest(
        _plan.Target,

        // The target version is the scaffold's Cratis package pin, so restore it alongside the project bytes.
        "22.87.0",
        _plan.Renderer,
        _plan.RendererVersion,
        _plan.ApplicationName,
        [.. Legacy(QualifiedCommonOutput.Restore(_plan, () => invoice_model.Plan(_model))).Where(artifact => !artifact.RelativePath.EndsWith("/Screens.scene.json", StringComparison.Ordinal)).Select(artifact => artifact.Kind == PlannedArtifactKind.Text
            ? PlannedArtifact.CreateText(
                artifact.RelativePath,
                PreviousRealization(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())),
                previous_slice_sources.Of(artifact, _model))
            : artifact)],
        _plan.Diagnostics);

    // Arc#3975 changes the host scaffold, not the historical Common/using/query-argument boundaries: restore only that exact Program.cs change.
    // Cratis/Stage#1242 hands the strings to Arc's localization: restore only the frontend shell and Stage module edits that does.
    static IEnumerable<PlannedArtifact> Legacy(IEnumerable<PlannedArtifact> artifacts) => SeparateSpecificationsLayout.RestoreWithLicenseHeader(artifacts.Select(OnBehalfReservation.Restore), "InvoiceApp", "Invoices")
        .Select(SceneJsonIndentation.Restore)
        .Select(artifact => ArcLocalizedFrontend.Restore(AvailabilityRegistrationOrder.Restore(artifact, "Invoices")))
        .Select(LocalSettingsReadme.Restore);

    // CPM keeps the backend Arc pins in Directory.Packages.props; frontend files may use the same version independently.
    static string PreviousRealization(string relativePath, string text)
    {
        var previous = FrozenScaffoldPins.Normalize(relativePath, PreviousFrontendEntryPoint.Restore(relativePath, text), previous: true);
        if (relativePath.EndsWith("Lookup.cs", StringComparison.Ordinal))
        {
            // Restore the frozen #350 primitive query signature and conversion, not the read-model property.
            previous = previous.Replace("IReadModels readModels, global::Invoices.Common.InvoiceId invoiceId)", "IReadModels readModels, string invoiceId)", StringComparison.Ordinal)
                .Replace("(global::Cratis.Chronicle.Events.EventSourceId)invoiceId)", "(global::Cratis.Chronicle.Events.EventSourceId)new global::Invoices.Common.InvoiceId(invoiceId))", StringComparison.Ordinal);
        }

        // Cratis/Stage#816 and Cratis/Stage#757 are the only changes to src/bindings.ts and package.json since this plan was frozen.
        return PreviousSceneBindingsAndResolutions.Restore(relativePath, previous);
    }
}
