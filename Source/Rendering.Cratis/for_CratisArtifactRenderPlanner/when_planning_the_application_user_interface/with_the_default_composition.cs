// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_the_application_user_interface.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_the_application_user_interface;

/// <summary>
/// The pinned fingerprint is the plan the renderer produces with the scoped shared-UI capability removed, so an
/// application plan is unchanged by that capability. Re-derive it only by planning with that capability reverted.
/// </summary>
public class with_the_default_composition : a_register_project_render_request
{
    // Re-frozen for Cratis/Stage#757: the only changed artifact is package.json, which gains the @cratis/fundamentals resolution.
    // Re-captured on Train 8b: relative to main, #660 adds CratisReadProtection On and #497 emits NotEmpty in RegisterProject; all other bytes match main.
    // Recomputed for Screenplay 4.254.0: the scaffold now emits the published matcher pin.
    // Recomputed for Chronicle 19.112.1, Arc 22.143.0 and Fundamentals 7.27.0: the scaffold now emits those package pins and the matching npm Arc pins.
    // Recomputed for the Microsoft.Extensions.Telemetry.Abstractions 10.11.0 pin (537a7b80, Cratis/Chronicle#5442): the backend scaffold now emits its central package version and the specifications project reference.
    // Re-frozen for #497's generated XML documentation and used-only specification imports;
    // Cratis.Specifications 5.1.0 and train 8b's Screenplay 4.256.0 / Arc 22.146.0 pins;
    // Components 4.37.0 and Scene 4.86.0 (the scaffold now emits those npm pins);
    // Components 4.38.1 (only the npm package pin changes).
    // Recomputed for merged Screenplay 4.258.0 and npm @cratis/scene 4.86.0.
    // Recomputed for Screenplay 4.259.0: the scaffold now emits the published matcher pin.
    // Re-frozen for Cratis/Stage#120 merged with train 10: authentication artifacts and host wiring on top of the train 10 output.
    // Re-frozen for Cratis/Stage#937: only Directory.Packages.props pins Pkcs to 10.0.14 and documents Xml runtime servicing.
    // Recomputed for Screenplay 5.0.0: the scaffold emits the 5.0.0 matcher pin.
    // Recomputed for Screenplay 5.1.0: the scaffold emits the 5.1.0 matcher pin.
    // Re-frozen after merging main (Screenplay 5.1.0) into train 10: the 4.259.0-era constants were stale.
    // Recaptured by the owning spec for train 11's merged pins and rendering deliveries.
    // Recomputed for Chronicle 19.117.0: the scaffold emits the matching package and development image pins.
    // Recomputed for Screenplay 5.3.1: the scaffold emits the matching matcher pin.
    // Recomputed for Cratis/Stage#967: the scaffold hosts Choreography 2.2.0 with Chronicle 19.124.0 and Arc 22.165.2.
    // Recomputed for Arc 22.166.0: the scaffold emits the matching backend and frontend pins.
    // Recomputed for Chronicle 19.129.0: the scaffold emits the matching package pins and development image tag.
    // Recomputed for Screenplay 5.10.0, Arc 22.168.0 and the main merge: the scaffold emits the matching pins, and npm Arc, Components and Scene at the published releases.
    // Recomputed for Chronicle 19.142.0 and Arc 22.176.0 on Screenplay 6.0.0 and Scene 5.0.0: only Directory.Packages.props, docker-compose.yml and package.json change.
    // Recomputed for the Scene 5.1.0 pins.
    // Recomputed for Chronicle 19.144.0 and Screenplay 6.4.0: only the scaffold pins change.
    // Recomputed for Arc 22.182.0: only the Arc pins in Directory.Packages.props and package.json change.
    // Recomputed for Screenplay 6.14.0: only the Screenplay pins in Directory.Packages.props and the scaffold catalog change.
    // Recomputed for Arc 22.184.0: only the Arc pins in Directory.Packages.props and package.json change.
    // Recomputed for Screenplay 6.22.0, Choreography 2.5.0 and Chronicle 19.148.0: only the pins in Directory.Packages.props and the scaffold catalog change.
    // Recomputed for the Scene 5.3.0 pins and the @cratis/scene.extensions dependency of the Stage runtime.
    // Recomputed for Screenplay 6.24.0: only the Screenplay pins in Directory.Packages.props and the scaffold catalog change.
    // Recomputed for the Scene 5.4.0 pins and Cratis Components 4.40.1 that Scene 5.4.0 requires.
    // Recomputed for Screenplay 6.27.0: only the Screenplay pins in Directory.Packages.props and the scaffold catalog change.
    // Recomputed for the availability manifest: Choreography 2.8.0 moves the scaffold pin.
    // Recomputed for Arc 23.8.0, Chronicle 19.162.0 and Choreography 2.9.0: only the pins in Directory.Packages.props and the scaffold catalog change.
    // Recomputed for Screenplay 6.29.0: only the Screenplay pins in Directory.Packages.props and the scaffold catalog change.
    // Re-frozen for Cratis/Stage#970: only Program.cs gains the Diagnostics import and defaults event-source id tracing to Omitted.
    // Recomputed for Cratis/Stage#1147: the Scene 6.0.1 pins of the Stage runtime and the scaffold, and the Screenplay 6.32.0 pins.
    // Recomputed after merging main into the #970 train: the #970 Program.cs change on top of the #1147 pins.
    // Recomputed for Screenplay 6.33.0 (Cratis/Stage#1052): only the Screenplay pins in Directory.Packages.props and the scaffold catalog change.
    // Recomputed for #1146's dependency sync and Arc#3975 together with main's DiagnosticSource 11 and proxy-generator runtime wiring.
    // Recomputed for the Arc 24.8.1, Showrunner 2.28.1 and Scene 6.2.1 npm pins from main: only package.json changes on top of #1146.
    // Recomputed for Chronicle 19.191.0 (Cratis/Stage#1206): only the Chronicle pins in Directory.Packages.props and docker-compose.yml change.
    // Recomputed for Cratis/Stage#1242: Screenplay 7.2.0 pins and the localization catalog exclusion in the application project.
    // Re-frozen for Cratis/Stage#1242 review: narrow the application project localization catalog exclusion.
    // Re-frozen for Cratis/Stage#1242: Arc 25.18.1, Chronicle 19.208.0 and their pins; the frontend shell mounts an Arc locale and src/stage.ts no longer carries the strings.
    // Re-frozen for Cratis/Stage#1247: only the Arc 25.20.1 and Components 4.83.0 pins change, which publish language packs.
    // Recomputed for Cratis/Stage#1255: only the Scene 6.3.0 npm pins in package.json change.
    // Recomputed for Cratis/Stage#1264: only the Scene 6.3.1 npm pins in package.json change.
    // Recomputed for Cratis/Stage#1289: only the Scene 6.3.3 npm pins in package.json change.
    // Re-frozen for Cratis/Stage#1266: optional frontend customization hook and local settings instructions.
    // Re-frozen for Cratis/Stage#1279: indented scene JSON
    // Re-frozen for Cratis/Stage#1292: the emitted Arc and Chronicle dependency pins changed.
    // Re-frozen for Cratis/Stage#995: only Program.cs gains a terminal 404 for /.cratis/on-behalf before the SPA fallback.
    // Re-frozen for Cratis/Stage#1368: only the Arc 25.50.0 NuGet and npm pins change.
    // Re-frozen for the Arc 25.72.0 NuGet and npm pins (Arc role declarations); only those pins change.
    // Re-frozen for Cratis/Stage#1275: only the Scene 6.7.0 npm pins in package.json change.
    // Re-frozen for Cratis/Stage#1384: preserve the authored projection name in an explicit projection class.
    // Re-frozen for the Arc 25.72.2, Chronicle 19.261.0 and Scene 6.11.0 pins; only those pins change.
    // Re-frozen for the updated package pins, including Arc 25.81.2, Chronicle 19.274.2, Scene 6.14.1 and Notes 5.19.1; only those pins change.
    // Re-frozen for Cratis/Stage#1541: only the Scene 6.14.0 npm pins in package.json change.
    // Re-frozen for Cratis/Stage#1594: only the Scene 6.15.0 npm pins in package.json change.
    // Re-frozen for Screenplay 7.62.0, Chronicle 19.280.0 and Arc 25.87.1 (npm and NuGet): only those pins and the Chronicle image change.
    // Re-frozen for Arc 25.93.0, Components 4.86.3, Fundamentals 7.41.1 and Notes 5.31.0: swapping those strings back recovers every previous digest.
    // Re-frozen for the Arc 25.93.1, Chronicle 19.280.3, Components 4.87.0 and Fundamentals 7.42.0 pins; no renderer code changed with them.
    // Re-frozen for the Arc 25.94.3 pin; no renderer code changed with it.
    // Re-frozen for the Chronicle 19.283.0 pin and image, and the managed identity, secret and idempotency builders it adds to the catalog.
    const string BeforeOnBehalf = "80158cf312fd310390f05bb88a9d3a8e743864381f840474ef71afa954642292";
    const string Indented = "87735e30a0637f9d99cef9b5760cc45cc2c48fbe87da157d4d49672fcb203c43";

    ArtifactRenderPlan _plan = null!;

    void Because() => _plan = CratisRendering.Plan(_model, _executionPlan, new(ArtifactRenderScopeKind.Application, _model.Application.Id), _options);

    [Fact] void should_plan_the_application() => _plan.Diagnostics.Any(diagnostic => diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error).ShouldBeFalse();
    [Fact] void should_compose_the_shared_user_interface() => _plan.Artifacts.Select(artifact => artifact.RelativePath).ShouldContain("src/bindings.ts");
    [Fact] void should_plan_the_pinned_bytes() => PlanFingerprint.Of(_plan).ShouldEqual(Indented);
    [Fact] void should_change_only_the_on_behalf_reservation_from_the_previous_frozen_plan() => PlanFingerprint.Of(_plan, restoreOnBehalfReservation: true).ShouldEqual(BeforeOnBehalf);
    [Fact] void should_change_only_scene_indentation() => PlanFingerprint.Of(_plan, restoreSceneIndentation: true, restoreOnBehalfReservation: true).ShouldEqual("517f3764e588b233836d1b7a32c97bc6509e1fe630ff367a5c2ac7d3395f65da");
    [Fact] void should_change_only_the_customizations_hook_and_local_settings_instructions() => PlanFingerprint.Of(_plan, restoreLocalSettingsAndCustomizations: true, restoreOnBehalfReservation: true).ShouldEqual("5046c24ab4cdcb301a9369b3f433880a87de5a214eb6508bd85ec30817ab7538");
    [Fact] void should_recover_the_previous_frozen_plan_after_restoring_both_changes() => PlanFingerprint.Of(_plan, restoreSceneIndentation: true, restoreLocalSettingsAndCustomizations: true, restoreOnBehalfReservation: true).ShouldEqual("2819f9d879c363be4622fe8fb61696e03b3000961b336277703743faca9190ea");
}
