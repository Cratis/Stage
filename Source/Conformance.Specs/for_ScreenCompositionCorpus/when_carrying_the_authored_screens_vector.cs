// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cratis.Screenplay.CanonicalCorpus;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Contracts.Scene;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisBackendApplicationScaffold.given;
using Cratis.Stage.Rendering.Cratis.for_CratisFrontendApplicationScaffold.given;
using Cratis.Stage.Rendering.Cratis.Scene;
using Xunit;

namespace Cratis.Stage.Conformance.Specs.for_ScreenCompositionCorpus;

/// <summary>
/// The screens vector's authored composition, translated by Stage and carried into a runnable plan.
/// </summary>
/// <remarks>
/// The authored Scene bytes are pinned. The vector's guarded Close action and guarded double click have guards
/// the Stage runtime evaluates, so they are carried into the runnable plan as authored. A guard it cannot
/// evaluate is still refused; that refusal is specified in Rendering.Cratis and Contracts.
/// </remarks>
public partial class when_carrying_the_authored_screens_vector : given.the_planned_screen_composition_corpus
{
    byte[] _bytes = null!;
    Exception? _refusal;
    ArtifactRenderPlan? _plan;
    ExecutableSemanticModel _model = null!;
    ImmutableArray<PlannedArtifact> _qualified = [];

    void Because()
    {
        var form = ScreenCompositionCorpus.V1.SourceForms.Single(_ => _.Name == "folder");
        _bytes = Encoding.UTF8.GetBytes(CanonicalSceneJson.Serialize(SceneOf(form.Documents)));
        var catalog = form.IdentityCatalogBytes;
        _refusal = Catch.Exception(() =>
        {
            var planned = Plan(form.Documents, catalog.AsSpan(), carryScene: true);
            _plan = planned.Plan;
            _model = planned.Model;

            // The previous pins predate resolved imports (#424), so they are compared with the fully qualified spelling.
            _qualified = QualifiedCommonOutput.Restore(_plan, () => Plan(form.Documents, catalog.AsSpan(), carryScene: true).Plan);
        });
    }

    // Scene 4.86.0 originally added empty onSubmit arrays to the two authored forms.
    // Re-frozen for Cratis/Stage#209 on Scene 4.86.0: native Close (-34 bytes) and double-click alternatives (-273 bytes).
    // Train 11 carries their authored submit navigation: +156 bytes for details and +153 for list.
    // Re-frozen for Screenplay 6 and Scene 5: the toolbar is an outlet of compact buttons, the navigation outlets and the structure are carried.
    // Re-frozen for Scene 5.1.0: the icon-only toolbar item carries "display":"icon" (+17 bytes).
    // Re-frozen for Cratis/Stage#1265: forms keep their populate declaration (the details form carries its item binding).
    [Fact] void should_pin_the_authored_scene_bytes() => Convert.ToHexStringLower(SHA256.HashData(_bytes)).ShouldEqual("8a1a4fc917301bbfebb61916a35b8c1c764ce5f9b583ec94834f52102a4581b2");

    // Re-frozen after train 11: the restored native guards plus the two authored submit continuations (23693 + 309 bytes).
    // Re-frozen for Cratis/Stage#1265: forms keep their populate declaration: +29 bytes for the details form's item binding.
    [Fact] void should_pin_the_authored_scene_length() => _bytes.Length.ShouldEqual(23981);
    [Fact] void should_show_the_icon_only_toolbar_item_as_its_icon() => Encoding.UTF8.GetString(_bytes).ShouldContain("\"display\":\"icon\"");
    [Fact] void should_carry_the_guarded_close_action() => Encoding.UTF8.GetString(_bytes).ShouldContain("\"alternatives\"");
    [Fact]
    void should_carry_the_guarded_double_click_branches()
    {
        var scene = JsonNode.Parse(_bytes)!;
        var screen = scene["screens"]!.AsArray().Single(screen => screen!["name"]!.GetValue<string>() == "WorkItemList")!;
        var bindings = screen["slotContent"]!["list"]![3]!["behaviors"]![0]!["bindings"];

        // The authored open-status branch precedes otherwise; neither its navigation nor the fallback may move or disappear.
        var expected = JsonNode.Parse("""
            [{
              "actions": [],
              "alternatives": [{
                "condition": {
                  "enumeration": ["open", "closed"],
                  "kind": "comparison",
                  "left": { "subject": "item.status" },
                  "operator": "Equal",
                  "right": "open"
                },
                "actions": [{
                  "arguments": [{ "name": "workItemId", "value": { "path": "item.workItemId" } }],
                  "kind": "Navigate",
                  "onFailure": [],
                  "onResult": [],
                  "onSuccess": [],
                  "screen": "WorkItemDetails"
                }]
              }],
              "otherwise": [{
                "arguments": [],
                "kind": "Notify",
                "level": "Info",
                "message": { "text": "This work item is closed" },
                "onFailure": [],
                "onResult": [],
                "onSuccess": []
              }],
              "trigger": { "kind": "DoubleClick" }
            }]
            """);

        JsonNode.DeepEquals(bindings, expected).ShouldBeTrue();
    }
    [Fact] void should_type_the_close_guard_by_the_enumeration_of_the_details_status() => Guards().Count(_ => _.Contains("\"left\":{\"subject\":\"item.status\"},\"operator\":\"Equal\",\"right\":\"open\"", StringComparison.Ordinal) && _.Contains("\"enumeration\":[\"open\",\"closed\"]", StringComparison.Ordinal)).ShouldBeGreaterThanOrEqual(2);
    [Fact] void should_type_every_status_comparison() => OpenStatusComparison.Count(Encoding.UTF8.GetString(_bytes)).ShouldEqual(ClosedEnumeration.Count(Encoding.UTF8.GetString(_bytes)));
    [Fact] void should_name_enumerations_as_the_scene_runtime_declares_them() => Encoding.UTF8.GetString(_bytes).ShouldContain("\"trigger\":{\"kind\":\"DoubleClick\"}");
    [Fact] void should_not_camel_case_an_enumeration_name() => Encoding.UTF8.GetString(_bytes).ShouldNotContain("\"kind\":\"doubleClick\"");
    [Fact] void should_plan_the_authored_scene_with_its_guards() => _refusal.ShouldBeNull();
    [Fact] void should_plan_without_warnings_or_errors() => _plan.Diagnostics.Where(diagnostic => diagnostic.Severity != ArtifactRenderDiagnosticSeverity.Information).ShouldBeEmpty();
    [Fact] void should_reassemble_the_canonical_scene_without_changing_its_tokens() => SceneJsonIndentation.Restore(_plan.Artifacts.Single(artifact => artifact.RelativePath == "scene.json")).Bytes.ShouldEqual(_bytes);

    // Re-frozen for Cratis/Stage#707: the default scaffold is React Aria; only the PrimeReact removal and the Scene 4.80.0 / Components 4.34.0 pins change.
    // Re-frozen for #437: only the Matching package pin and host reference are added.
    // Re-frozen for Cratis/Stage#816 and Cratis/Stage#757: only src/bindings.ts command imports and the package.json fundamentals resolution change.
    // Re-frozen for #741 (.gitignore gains .yarn/) and #734 (.yarnrc.yml preapproves @cratis/*).
    // Re-frozen when Debug specifications gained the Chronicle.Testing telemetry dependency.
    // Re-frozen for Cratis/Stage#209 on Scene 4.86.0: reviewed native guards and restored runtime guard/message bridges.
    // Re-frozen after train 11: submit continuations, response contracts/reference schemas and bundled runtime changes;
    // generated documentation/specification imports, Entra host artifacts/wiring/dependencies and Yarn preapprovals.
    // Re-captured by execution for train 11 merge (#209/#857 with #925): native guards on Scene 4.87.0 and merged scaffold/runtime output.
    // Re-frozen for Screenplay 6 and Scene 5: only the scene and the WorkItemList screen fragment change.
    // Re-frozen for Scene 5.1.0: only the scene and the WorkItemList screen fragment change (the icon-only toolbar item).
    // Re-frozen for Cratis/Stage#970: only Program.cs gains the Diagnostics import and defaults event-source id tracing to Omitted.
    // Re-frozen for Cratis/Stage#1265: forms keep their populate declaration: only the scene, src/stage-scene.json and the WorkItemDetails screen fragment change.
    [Fact] void should_confine_changes_to_common_and_using_placement() => FrozenScaffoldPins.Digest(_plan, Legacy(_qualified)).ShouldEqual("69cb305f6b8f02f4309a778dacf50b8c2d2b70c29866c5c39a36985815118931");

    // Re-frozen when the license header became the caller's choice and specifications moved into the application project.
    // Re-frozen for #424: generated C# uses short type names and using directives above the namespace.
    // Re-frozen for Cratis/Stage#816 and Cratis/Stage#757: only src/bindings.ts command imports and the package.json fundamentals resolution change.
    // Re-captured on Train 8b: only #660 adds CratisReadProtection On relative to main; all Scene artifacts match main.
    // Re-frozen for #741: only .gitignore gains the .yarn/ line.
    // Re-frozen for Cratis/Stage#209 on Scene 4.86.0: reviewed native guards and restored runtime guard/message bridges.
    // Re-frozen after train 11: submit continuations, response contracts/reference schemas and bundled runtime changes;
    // generated documentation/specification imports, Entra host artifacts/wiring/dependencies and Yarn preapprovals.
    // Re-captured by execution for train 11 merge (#209/#857 with #925): native guards on Scene 4.87.0 and merged scaffold/runtime output.
    // Re-frozen for Screenplay 6 and Scene 5: only the scene and the WorkItemList screen fragment change.
    // Re-frozen for Scene 5.1.0: only the scene and the WorkItemList screen fragment change (the icon-only toolbar item).
    // Re-frozen for Cratis/Stage#970: only Program.cs gains the Diagnostics import and defaults event-source id tracing to Omitted.
    // Re-frozen for Arc#3975 together with main's DiagnosticSource 11 and proxy-generator runtime wiring.
    // Re-frozen for Cratis/Stage#1242: the application project excludes frontend localization catalogs from backend content.
    // Re-frozen for Cratis/Stage#1242: the frontend shell mounts an Arc locale and generates the catalog loaders, and src/stage.ts no longer carries the strings.
    // Re-frozen for Cratis/Stage#1265: forms keep their populate declaration: only the scene, src/stage-scene.json and the WorkItemDetails screen fragment change.
    // Re-frozen for Cratis/Stage#1266: only main.tsx adds the optional frontend customization hook.
    // Re-frozen for Cratis/Stage#1266: only README.md documents the local settings file and Development run command.
    // Re-frozen for Cratis/Stage#1279: indented scene JSON
    // Re-frozen for Cratis/Stage#995: only Program.cs gains a terminal 404 for /.cratis/on-behalf before the SPA fallback.
    [Fact] void should_pin_the_partitioned_artifact_digest() => FrozenScaffoldPins.Digest(_plan).ShouldEqual("4e409047926902613faa7924799d3a1d5e40c608494bcf0f0fb6c979fb7f8c79");
    [Fact] void should_change_only_the_on_behalf_reservation_from_the_previous_frozen_plan() => FrozenScaffoldPins.Digest(_plan, _plan.Artifacts.Select(OnBehalfReservation.Restore)).ShouldEqual("6e146526be67b42b69cf0c84129abf73e411d651d6b6e2f2444f7374f45cbef5");
    [Fact] void should_change_only_the_local_settings_instructions_from_the_previous_frozen_plan() => FrozenScaffoldPins.Digest(_plan, _plan.Artifacts.Select(OnBehalfReservation.Restore).Select(SceneJsonIndentation.Restore).Select(LocalSettingsReadme.Restore)).ShouldEqual("4beefca64bcfdfada8b915c18c3c864c673c3b14e2a1587e167decf1dfc2392d");
    [Fact] void should_change_only_the_customizations_hook_from_the_previous_frozen_plan() => FrozenScaffoldPins.Digest(_plan, _plan.Artifacts.Select(OnBehalfReservation.Restore).Select(LocalSettingsReadme.Restore).Select(CustomizationsHook.Restore)).ShouldEqual("27220175b9fe15f6fc166f185d0b2f033c17d77e27c1d7b503a539a671a54aa9");
    [Fact] void should_change_only_scene_indentation() => FrozenScaffoldPins.Digest(_plan, _plan.Artifacts.Select(OnBehalfReservation.Restore).Select(SceneJsonIndentation.Restore)).ShouldEqual("03430d2c809d684aa663a785f1327879f8a605b4aa481af43e756a95dea6a9f9");
    [Fact] void should_recover_the_previous_frozen_plan_after_restoring_both_changes() => FrozenScaffoldPins.Digest(_plan, _plan.Artifacts.Select(OnBehalfReservation.Restore).Select(SceneJsonIndentation.Restore).Select(LocalSettingsReadme.Restore).Select(CustomizationsHook.Restore)).ShouldEqual("cf170230ea5edadcdb86284a3198923fd6ed6077429a14f98a422b4f910e7736");

    // The #209 restoration removed 34 details bytes and 273 list bytes on Scene 4.86.0.
    // Train 11 adds the authored submit navigation: details 9773 -> 9929; list 6402 -> 6555; comments is unchanged.
    // Screenplay 6 and Scene 5: the list's toolbar is an outlet of compact buttons, 6555 -> 5670.
    // Re-frozen for Cratis/Stage#1265: forms keep their populate declaration: details 9929 -> 9958 for its form's item binding.
    [Fact] void should_pin_the_screen_fragments() => string.Join('\n', _plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith("/Screens.scene.json", StringComparison.Ordinal)).Select(artifact => $"{artifact.RelativePath} {artifact.Sha256} {artifact.Bytes.Length}")).ShouldEqual("""
        Workspaces/Tracking/WorkItemComments/Screens.scene.json acd7f05ae339201f3867044a5a7ae3e7f3501e0ae90aac9b9742fa24cc0b98da 2270
        Workspaces/Tracking/WorkItemDetails/Screens.scene.json 98a9a75670e1d65aab2bb6e13b12e67fa527a890c1a5517155d221045f21821b 9958
        Workspaces/Tracking/WorkItemList/Screens.scene.json ae527ba9604dad7cb784ab3fbd63fe05b81290ec07f9058c986224811947edb6 5687
        """);

    // Restore only Arc#3975's exact Program.cs host-order change; the older Common/using-only assertion stays unchanged.
    static IEnumerable<PlannedArtifact> Legacy(IEnumerable<PlannedArtifact> artifacts) => SeparateSpecificationsLayout.RestoreWithLicenseHeader(artifacts.Select(OnBehalfReservation.Restore), ApplicationName, ApplicationName)
        .Select(artifact => AvailabilityRegistrationOrder.Restore(artifact, ApplicationName))

        // Cratis/Stage#1242 hands the strings to Arc's localization: restore only the frontend shell and Stage module edits that does.
        .Select(ArcLocalizedFrontend.Restore)
        .Select(SceneJsonIndentation.Restore)
        .Select(artifact => artifact.Kind == PlannedArtifactKind.Text
            ? PlannedArtifact.CreateText(
                artifact.RelativePath,
                LegacyReadProtection.Restore(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())),
                artifact.Sources)
            : artifact)
        .Select(LocalSettingsReadme.Restore);

    public static TheoryData<string> Forms => [.. ScreenCompositionCorpus.V1.SourceForms.Select(form => form.Name)];

    [Theory]
    [MemberData(nameof(Forms))]
    public void should_carry_identical_fragments_and_preserve_each_source_forms_scene(string name)
    {
        var form = ScreenCompositionCorpus.V1.SourceForms.Single(form => form.Name == name);
        var plan = Plan(form.Documents, form.IdentityCatalogBytes.AsSpan(), carryScene: true).Plan;
        Fragments(plan).ShouldEqual(Fragments(_plan));
        SceneJsonIndentation.Restore(plan.Artifacts.Single(artifact => artifact.RelativePath == "scene.json")).Bytes.ShouldEqual(Encoding.UTF8.GetBytes(CanonicalSceneJson.Serialize(SceneOf(form.Documents))));
    }

    static IEnumerable<string> Fragments(ArtifactRenderPlan plan) => plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith("/Screens.scene.json", StringComparison.Ordinal))
        .Select(artifact => $"{artifact.RelativePath} {artifact.Sha256} {string.Join(',', artifact.Sources)}");

    IEnumerable<string> Guards() => GuardComparison.Matches(Encoding.UTF8.GetString(_bytes)).Select(_ => _.Value);

    [GeneratedRegex("\"subject\":\"item\\.status\"\\}[^}]*\"right\":\"open\"", RegexOptions.None, 1000)]
    private static partial Regex OpenStatusComparison { get; }

    [GeneratedRegex("\"enumeration\":\\[\"open\",\"closed\"\\]", RegexOptions.None, 1000)]
    private static partial Regex ClosedEnumeration { get; }

    [GeneratedRegex("\\{\"kind\":\"comparison\"[^{}]*\\{[^{}]*\\}[^{}]*\\}|\\{\"[^{}]*\"kind\":\"comparison\"[^{}]*\\{[^{}]*\\}[^{}]*\\}", RegexOptions.None, 1000)]
    private static partial Regex GuardComparison { get; }
}
