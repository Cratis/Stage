// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_rendering_rehearsals;

public class with_declared_rehearsals : Specification
{
    SemanticCompilation _compilation = null!;
    ArtifactRenderProfile _profile = null!;
    ArtifactRenderPlan _plan = null!;
    string _registration = string.Empty;
    string _program = string.Empty;
    string _readme = string.Empty;
    JsonElement _settings;

    void Establish()
    {
        _compilation = a_model_with_rehearsals.Compile();
        _profile = a_model_with_rehearsals.Profile(_compilation);
    }

    void Because()
    {
        _plan = a_model_with_rehearsals.Plan(_compilation, _profile);
        _registration = a_model_with_rehearsals.Text(_plan, "GeneratedRehearsals/Registration.cs") ?? string.Empty;
        _program = a_model_with_rehearsals.Text(_plan, "Program.cs") ?? string.Empty;
        _readme = a_model_with_rehearsals.Text(_plan, "README.md") ?? string.Empty;
        _settings = JsonElement.Parse(a_model_with_rehearsals.Text(_plan, "appsettings.json") ?? "{}");
    }

    [Fact] void should_render_successfully() => Assert.True(_plan.Success, string.Join("; ", _plan.Diagnostics));
    [Fact] void should_declare_the_rehearsal_through_arc() => _registration.ShouldContain("global::Cratis.Arc.Rehearsals.ArcBuilderRehearsalExtensions.WithRehearsal(arc, \"Staging\", rehearsal =>");
    [Fact] void should_describe_the_rehearsal() => _registration.ShouldContain("rehearsal.Description(\"Against the partners' test systems\");");
    [Fact] void should_grant_the_audiences_of_the_preset() => _registration.ShouldContain("rehearsal.Grants(\"Preview\");");
    [Fact] void should_suspend_the_parts_of_the_preset() => _registration.ShouldContain("rehearsal.Suspends(\"Payments/Settlement\");");
    [Fact] void should_make_the_rehearsal_available_to_the_audiences_of_its_gate() => _registration.ShouldContain("rehearsal.Available(Gate(global::Cratis.Arc.Availability.AvailabilityExpression.AnyOf(global::Cratis.Arc.Availability.AvailabilityExpression.For(\"Rehearsers\"), global::Cratis.Arc.Availability.AvailabilityExpression.For(\"Testers\"))));\n            rehearsal.Authorize(\"RehearsalUsers\");");
    [Fact] void should_authorize_with_the_policy_the_command_is_authorized_with() => _plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith("Policy.cs", StringComparison.Ordinal)).Select(artifact => artifact.RelativePath).ShouldContainOnly("GeneratedPolicies/RehearsalUsersPolicy.cs");
    [Fact] void should_let_the_overrides_audience_narrow_availability_with_its_policy() => _registration.ShouldContain("rehearsal.AllowsOverrides(global::Cratis.Arc.Switching.AvailabilityOverridePermission.Narrow, overrides =>\n            {\n                overrides.Available(Gate(global::Cratis.Arc.Availability.AvailabilityExpression.AllOf(global::Cratis.Arc.Availability.AvailabilityExpression.For(\"Testers\"), new global::Cratis.Arc.Availability.AvailableNotAudience(\"Preview\"))));\n                overrides.Authorize(\"RehearsalUsers\");\n            });");
    [Fact] void should_let_the_overrides_audience_widen_availability() => _registration.ShouldContain("rehearsal.AllowsOverrides(global::Cratis.Arc.Switching.AvailabilityOverridePermission.Widen, overrides =>\n            {\n                overrides.Available(Gate(global::Cratis.Arc.Availability.AvailabilityExpression.For(\"Testers\")));\n            });");
    [Fact] void should_say_who_may_select_each_rehearsal() => _readme.ShouldContain("| Staging | an availability gate and policy `RehearsalUsers` | narrow, by an availability gate and policy `RehearsalUsers` | Preview | Payments/Settlement |");
    [Fact] void should_declare_a_rehearsal_without_a_preset() => _registration.ShouldContain("WithRehearsal(arc, \"Demo\", rehearsal =>\n        {\n            Configure(\"Demo\", rehearsal);\n        });");
    [Fact] void should_leave_merging_into_production_off() => _registration.Split('\n').Where(line => !line.TrimStart().StartsWith("///", StringComparison.Ordinal)).ShouldEachConformTo(line => !line.Contains("AllowMerge", StringComparison.Ordinal));
    [Fact] void should_let_the_application_opt_a_rehearsal_into_merging() => _registration.ShouldContain("static partial void Configure(string name, global::Cratis.Arc.Rehearsals.RehearsalBuilder rehearsal);");
    [Fact] void should_declare_the_rehearsals_on_the_arc_builder() => _program.ShouldContain("configureArcBuilder: arc => Partners.GeneratedRehearsals.Registration.Register(arc.WithMongoDB()),");
    [Fact] void should_bind_the_rehearsal_value_over_the_production_key() => _settings.GetProperty("rehearsals").GetProperty("Staging").GetProperty("systems").GetProperty("PartnerApi").GetProperty("baseUrl").GetString().ShouldEqual("https://sandbox.partner.example");
    [Fact] void should_leave_the_production_value_to_the_deployment() => _settings.GetRawText().ShouldNotContain("https://api.partner.example");
    [Fact] void should_never_write_a_secret_setting() => _settings.GetProperty("rehearsals").GetProperty("Staging").GetProperty("systems").GetProperty("PartnerApi").TryGetProperty("apiKey", out _).ShouldBeFalse();
    [Fact] void should_name_the_configuration_a_rehearsal_secret_must_become() => _readme.ShouldContain("| PartnerSandboxKey | `rehearsals:Staging:systems:PartnerApi:apiKey` |");
}
#endif
