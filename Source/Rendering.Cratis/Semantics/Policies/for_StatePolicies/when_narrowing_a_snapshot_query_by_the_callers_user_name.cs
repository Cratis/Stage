// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using System.Security.Claims;
using Cratis.Arc.Authorization;
using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using NSubstitute;
using Xunit;
using ReadModelsStandIn = Cratis.Stage.Rendering.Cratis.Semantics.Policies.for_StatePolicies.when_rendering_a_query_that_narrows_its_rows.ReadModelsStandIn;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Policies.for_StatePolicies;

public class when_narrowing_a_snapshot_query_by_the_callers_user_name : Specification
{
    const string Source = """
        policy Owner
          reads VesselPlan as plan by vesselId
          require plan.owner == $identity.userName
        policy OtherOwner
          reads VesselPlan as plan by vesselId
          require plan.owner != $identity.userName
        policy NotOwner
          reads VesselPlan as plan by vesselId
          require not (plan.owner == $identity.userName)
        policy OwnerOrShared
          reads VesselPlan as plan by vesselId
          require plan.owner == $identity.userName or plan.owner == "bob"
        policy OwnerId
          reads VesselPlan as plan by vesselId
          require plan.owner == $identity.id
        policy OwnerWithBoth
          reads VesselPlan as plan by vesselId
          require plan.owner == $identity.id or plan.owner == $identity.userName
        policy SignedIn
          require authenticated
        policy Guest
          require not authenticated
        policy SignedInOrShared
          reads VesselPlan as plan by vesselId
          require authenticated or plan.owner == "bob"
        module Fleet
          feature Vessels
            slice StateView VesselList
              readmodel Vessel
                vesselId String key
              readmodel VesselPlan
                vesselId String key
                owner String
              event VesselRegistered
              event VesselAssigned
                owner String
              projection RegisterVessel => Vessel
                from VesselRegistered
                  vesselId = $eventSourceId
              projection RecordVesselPlan => VesselPlan
                from VesselAssigned
                  vesselId = $eventSourceId
                  owner = owner
              query OwnVessels => Vessel[]
                narrow Owner
              query OtherVessels => Vessel[]
                narrow OtherOwner
              query NotOwnVessels => Vessel[]
                narrow NotOwner
              query OwnOrSharedVessels => Vessel[]
                narrow OwnerOrShared
              query OwnById => Vessel[]
                narrow OwnerId
              query OwnByBoth => Vessel[]
                narrow OwnerWithBoth
              query SignedInVessels => Vessel[]
                narrow SignedIn
              query GuestVessels => Vessel[]
                narrow Guest
              query SignedInOrSharedVessels => Vessel[]
                narrow SignedInOrShared
        """;

    static readonly string[] _owners = ["alice", "bob"];
    LoadedSemanticModel _loaded = null!;
    SemanticWorld _world = null!;
    Assembly _assembly = null!;

    public static TheoryData<string, string?, string?, string?, string> Cases => new()
    {
        { "OwnVessels", "alice", "bob", "bob", "bob" },
        { "OwnVessels", "alice", "id-only", null, "" },
        { "OwnVessels", "custom", null, "alice", "alice" },
        { "OwnVessels", "preferred", null, "alice", "alice" },
        { "OwnVessels", "agreeing", null, "alice", "alice" },
        { "OwnVessels", "Alice", null, "Alice", "" },
        { "OtherVessels", "alice", null, "alice", "bob" },
        { "NotOwnVessels", "alice", null, "alice", "bob" },
        { "OwnOrSharedVessels", "alice", null, "alice", "alice,bob" },
        { "OwnVessels", "id-only", null, null, "" },
        { "OtherVessels", "id-only", null, null, "" },
        { "NotOwnVessels", "id-only", null, null, "" },
        { "OwnOrSharedVessels", "id-only", null, null, "" },
        { "OwnVessels", "empty", null, null, "" },
        { "OwnVessels", "blank-with-fallback", null, null, "" },
        { "OwnVessels", "disagreeing", null, null, "" },
        { "OwnVessels", "conflicting", null, null, "" },
        { "OwnOrSharedVessels", "unsigned-secondary", null, null, "" },
        { "OwnOrSharedVessels", "unsigned-primary", null, null, "" },
        { "OwnVessels", "ignore-unsigned", null, "alice", "alice" },
        { "OwnOrSharedVessels", null, null, null, "" },
        { "OwnById", "alice", null, "alice", "" },
        { "OwnByBoth", "alice", null, "alice", "" },
        { "OwnByBoth", "id-only", null, null, "" },
        { "OwnByBoth", "both", null, "alice", "alice" },
        { "SignedInVessels", "id-only", null, null, "alice,bob" },
        { "GuestVessels", null, null, null, "alice,bob" },
        { "SignedInOrSharedVessels", null, null, null, "bob" }
    };

    [Fact]
    public void should_refuse_observable_narrowing_instead_of_returning_rows()
    {
        var source = Source.Replace("query OwnVessels => Vessel[]", "query OwnVessels => observable Vessel[]", StringComparison.Ordinal);
        var plan = opaque_policy_model.Plan(source);
        plan.Success.ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n        authorize SignedIn")]
    public void should_refuse_generated_specifications_that_cannot_apply_row_narrowing(string authorization)
    {
        var source = Source.Replace("        narrow Owner\n", $"        narrow Owner{authorization}\n", StringComparison.Ordinal) + "\n" + """
                  specification OnlyOwnedVessels
                    given caller
                      authenticated
                      userName "alice"
                    given VesselRegistered
                      for "alice"
                    given VesselAssigned
                      for "alice"
                      owner = "alice"
                    then query OwnVessels exactly
                      result
                        vesselId = "alice"
            """;
        var loaded = opaque_policy_model.Load(source);
        var plan = opaque_policy_model.Plan(loaded);
        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        var specification = loaded.Model.Application.Modules.Single().Features.Single().Slices.Single().Specifications.Single();
        plan.Refusals.Single().Artifact.ShouldEqual(specification.Id);
        plan.Artifacts.Any(artifact => artifact.Sources.Contains(specification.Id)).ShouldBeFalse();
    }

    void Establish()
    {
        _loaded = opaque_policy_model.Load(Source);
        var plan = opaque_policy_model.Plan(_loaded);
        plan.Diagnostics.ShouldBeEmpty();
        plan.Success.ShouldBeTrue();
        _assembly = opaque_policy_model.Compile(plan);
        var models = _loaded.Plan.ReadModels.Values;
        var vessel = models.Single(model => model.Name == "Vessel");
        var vesselPlan = models.Single(model => model.Name == "VesselPlan");
        var ownerProperty = vesselPlan.Properties.Single(property => property.Name == "owner");
        _world = SemanticWorld.Create([], [.. _owners.SelectMany(owner => new[]
        {
            new SemanticReadModelInstance(vessel.Id, new SemanticTextValue(owner), [new(vessel.Properties.Single().Id, new SemanticTextValue(owner))]),
            new SemanticReadModelInstance(vesselPlan.Id, new SemanticTextValue(owner), [new(vesselPlan.Properties.Single(property => property.IsIdentifier).Id, new SemanticTextValue(owner)), new(ownerProperty.Id, new SemanticTextValue(owner))])
        })]);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task should_keep_the_same_rows_as_the_sandbox(string query, string? ambient, string? authorized, string? userName, string expected)
    {
        var actual = await Narrow(query, Principal(ambient), Principal(authorized));
        var variant = authorized ?? ambient;
        var sandbox = InTheSandbox(query, Principal(variant)?.Identity?.IsAuthenticated == true, userName, new[] { "id-only", "both" }.Contains(variant, StringComparer.Ordinal) ? "alice" : null);

        actual.ShouldEqualInAnyOrder(expected.Split(',', StringSplitOptions.RemoveEmptyEntries));
        actual.ShouldEqualInAnyOrder(sandbox);
    }

    static ClaimsPrincipal? Principal(string? variant) => variant switch
    {
        null => null,
        "id-only" => new(new ClaimsIdentity([Identifier()], "fixture")),
        "both" => new(new ClaimsIdentity([Identifier(), Name("alice")], "fixture")),
        "empty" => new(new ClaimsIdentity([Name(string.Empty)], "fixture")),
        "blank-with-fallback" => new(new ClaimsIdentity([Name(" "), new Claim("preferred_username", "alice")], "fixture")),
        "agreeing" => new([new ClaimsIdentity([Name("alice")], "fixture"), new ClaimsIdentity([Name("alice")], "fixture")]),
        "disagreeing" => new([new ClaimsIdentity([Name("alice")], "fixture"), new ClaimsIdentity([Name("bob")], "fixture")]),
        "conflicting" => new(new ClaimsIdentity([Name("alice"), Name("bob")], "fixture")),
        "unsigned-secondary" => new([new ClaimsIdentity("fixture"), new ClaimsIdentity([Name("alice"), Identifier()])]),
        "unsigned-primary" => new([new ClaimsIdentity([Name("alice"), Identifier()]), new ClaimsIdentity([Name("alice")], "fixture")]),
        "ignore-unsigned" => new([new ClaimsIdentity([Name("alice")], "fixture"), new ClaimsIdentity([Name("bob")])]),
        "custom" => new(new ClaimsIdentity([new Claim("fixture:name", "alice"), Name("bob")], "fixture", "fixture:name", ClaimTypes.Role)),
        "preferred" => new(new ClaimsIdentity([new Claim("preferred_username", "alice")], "fixture")),
        var owner => new(new ClaimsIdentity([Name(owner)], "fixture"))
    };

    static Claim Name(string owner) => new(ClaimTypes.Name, owner);

    static Claim Identifier() => new(ClaimTypes.NameIdentifier, "alice");

    async Task<string[]> Narrow(string query, ClaimsPrincipal? ambient, ClaimsPrincipal? authorized)
    {
        var vessel = _assembly.GetTypes().Single(type => type.Name == "Vessel");
        var plan = _assembly.GetTypes().Single(type => type.Name == "VesselPlan");
        var rows = _owners.Select(owner => Activator.CreateInstance(vessel, owner)!).ToList();
        var plans = _owners.ToDictionary(owner => owner, owner => plan.GetConstructors().Single().Invoke(
            [.. plan.GetConstructors().Single().GetParameters().Select(_ => owner)]));
        var readModels = ReadModelsStandIn.Create(vessel, rows, plan, plans, unreadable: string.Empty);
        var principalAccessor = Substitute.For<ICurrentPrincipalAccessor>();
        principalAccessor.Current.Returns(ambient);
        var narrowingType = _assembly.GetTypes().Single(type => type.Name == $"{query}Narrowing");
        var narrowing = (IQueryRowNarrowing)Activator.CreateInstance(narrowingType, readModels, principalAccessor)!;
        var context = new QueryContext($"Fleet.Vessels.{query}", CorrelationId.New(), Paging.NotPaged, Sorting.None) { ReceivedAt = opaque_policy_model.Receipt };
        if (authorized is not null)
        {
            typeof(QueryContext).GetProperty(nameof(QueryContext.AuthorizedPrincipal))!.SetValue(context, authorized);
        }

        var predicate = (await narrowing.GetPredicate(vessel, context))!.Compile();
        return [.. rows.Where(row => (bool)predicate.DynamicInvoke(row)!).Select(row => (string)vessel.GetProperty("VesselId")!.GetValue(row)!)];
    }

    string[] InTheSandbox(string query, bool authenticated, string? userName, string? id)
    {
        var queryId = _loaded.Plan.Queries.Values.Single(candidate => candidate.Name == query).Id;
        var request = SemanticExecutionRequest.ForQueries([new(queryId, SemanticValue.Null)]) with
        {
            Caller = new SemanticCaller(authenticated, [], []) { Id = id, UserName = userName }
        };
        var result = new SemanticEvaluator().Execute(_loaded.Plan, _world, request);
        result.ShouldBeOfExactType<SemanticAccepted>();
        return [.. ((SemanticAccepted)result).Queries.Single().Results.Select(row => ((SemanticTextValue)row.Key).Value)];
    }
}
#endif
