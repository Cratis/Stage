// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cratis.Stage.Host.for_SandboxPersona;

/// <summary>
/// The commands run with the caller each persona gets, because the roles alone do not show that a skipped policy still refuses.
/// </summary>
public class when_policies_exclude_a_role : given.a_persona_model
{
    const string Source = """
        policy ClerksOnly
          require role "Clerk" and not role "Guest"
        policy GuestsOnly
          require role "Guest"
        policy UnblockedOnly
          require role "Member" and not claim "blocked" matches "yes"
        persona Clerk
          policy ClerksOnly
        persona ClerkBeforeGuest
          policy ClerksOnly
          policy GuestsOnly
        persona GuestBeforeClerk
          policy GuestsOnly
          policy ClerksOnly
        persona Unblocked
          policy UnblockedOnly
          policy GuestsOnly
        module Reports
          feature Filing
            slice StateChange FileReport
              command FileReport
                reportId Uuid identifier
                authorize ClerksOnly
                produces ReportFiled
                  for reportId
              event ReportFiled
            slice StateChange ReadReport
              command ReadReport
                reportId Uuid identifier
                authorize GuestsOnly
                produces ReportRead
                  for reportId
              event ReportRead
        """;

    readonly Dictionary<string, string[]> _roles = [];
    readonly Dictionary<(string Persona, string Command), SemanticExecutionResult> _results = [];

    async Task Because()
    {
        var application = Parse(Source);
        var plan = compiled_plan.From(Source);
        var runtime = new a_semantic_fact_log().Runtime(plan, SemanticWorld.Empty);
        foreach (var persona in application.Personas ?? [])
        {
            var principal = SandboxPersona.Create(persona, persona.Name, application, NullLogger.Instance);
            _roles[persona.Name] = [.. principal.FindAll(ClaimTypes.Role).Select(claim => claim.Value)];
            foreach (var command in plan.Commands.Values)
            {
                var payload = new Dictionary<string, JsonElement> { ["reportId"] = JsonSerializer.SerializeToElement(Guid.NewGuid()) };
                _results[(persona.Name, command.Name)] = await runtime.Execute(command, payload, principal, new(DateTimeOffset.UtcNow, "subject", "name", "user"), false);
            }
        }
    }

    [Fact] void should_give_the_persona_the_required_role_only() => _roles["Clerk"].ShouldContainOnly("Clerk");
    [Fact] void should_let_the_persona_run_what_its_policy_allows() => Accepted("Clerk", "FileReport").ShouldBeTrue();
    [Fact] void should_skip_a_later_policy_that_requires_the_excluded_role() => _roles["ClerkBeforeGuest"].ShouldContainOnly("Clerk");
    [Fact] void should_run_the_command_behind_the_earlier_exclusion() => Accepted("ClerkBeforeGuest", "FileReport").ShouldBeTrue();
    [Fact] void should_refuse_the_command_behind_the_skipped_requirement() => Unauthorized("ClerkBeforeGuest", "ReadReport").ShouldBeTrue();
    [Fact] void should_skip_a_later_policy_that_excludes_a_granted_role() => _roles["GuestBeforeClerk"].ShouldContainOnly("Guest");
    [Fact] void should_run_the_command_behind_the_earlier_requirement() => Accepted("GuestBeforeClerk", "ReadReport").ShouldBeTrue();
    [Fact] void should_refuse_the_command_behind_the_skipped_exclusion() => Unauthorized("GuestBeforeClerk", "FileReport").ShouldBeTrue();
    [Fact] void should_still_skip_a_policy_that_excludes_a_claim() => _roles["Unblocked"].ShouldContainOnly("Guest");

    bool Accepted(string persona, string command) => _results[(persona, command)] is SemanticAccepted;

    bool Unauthorized(string persona, string command) => _results[(persona, command)] is SemanticRejected { Category: SemanticRejectionCategory.Unauthorized };
}
