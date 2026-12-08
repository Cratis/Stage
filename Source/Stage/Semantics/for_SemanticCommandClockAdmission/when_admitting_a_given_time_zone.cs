// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticCommandClockAdmission;

public class when_admitting_a_given_time_zone
{
    [Theory]
    [InlineData("time zone configurable default \"Europe/Berlin\"")]
    [InlineData("time zone \"Europe/Berlin\"")]
    public void should_admit_the_pin_and_skip_the_branch_it_makes_false(string declaration)
    {
        var plan = Compile(declaration);
        var specification = plan.Specifications.Values.Single();
        var command = plan.Commands.Values.Single();
        SemanticRunAdmission.RunStanding(plan.Model, new HashSet<SemanticId>()).UnknownMembers.ShouldBeEmpty();
        SemanticRunAdmission.Check(plan, specification).ShouldBeNull();
        var productions = SemanticProductionComparison.TakenAtRuntime(plan.Model.Application, command, specification);
        plan.Events[productions.Single().EventContract].Name.ShouldEqual("Kept");
    }

    [Fact]
    public void should_keep_context_members_refused_even_with_a_pin()
    {
        var plan = Compile("time zone configurable default \"Europe/Berlin\"\ncontext\n  billingZone time zone");
        SemanticRunAdmission.Check(plan, plan.Specifications.Values.Single()).ShouldNotBeNull();
    }

    [Fact]
    public void should_keep_the_configurable_zone_and_pin_unknown_to_the_renderer()
    {
        var plan = Compile("time zone configurable default \"Europe/Berlin\"");
        var model = plan.Model;
        var owners = SemanticVersionFeatures.Slices(model.Application).Select(slice => slice.Id).Append(model.Application.Id).ToHashSet();
        var scope = EsmRangeSurface.Scope(owners, new HashSet<SemanticId>());
        var standing = EsmSupportStanding.Evaluate(CratisEsmSupport.Descriptor, model, EsmRangeSurface.Known, scope);
        var unknown = SemanticCommandClockAdmission.Known(standing, model).UnknownMembers;
        unknown.ShouldContain(member => member.Member == "SemanticTimeZone.Configurable");
        unknown.ShouldContain(member => member.Member == "SemanticSpecification.GivenTimeZone");
    }

    static SemanticExecutionPlan Compile(string declaration)
    {
        var source = declaration + "\n" + """
            module Scheduling
              feature Windows
                slice StateChange Keep
                  command Keep
                    id String identifier
                    at Date
                    produces when at == today
                      Skipped
                        for id
                    produces Kept
                      for id
                  event Skipped
                  event Kept
                  specification Rule
                    given clock "2026-03-28T23:30:00Z"
                    given time zone "UTC"
                    when Keep
                      id = "window"
                      at = "2026-03-29"
                    then Kept
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("ScenarioCalendar"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("app"), "app", "application.play", source);
        var compilation = new SemanticModelCompiler().Compile("ScenarioCalendar", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model);
        Assert.True(plan.Success, string.Join(';', plan.Issues));
        return plan.Plan!;
    }
}
