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

public class when_narrowing_a_snapshot_query_by_the_caller : Specification
{
    const string Source = """
        policy Owner
          reads VesselPlan as plan by vesselId
          require plan.owner == $identity.id
        policy OtherOwner
          reads VesselPlan as plan by vesselId
          require plan.owner != $identity.id
        policy NotOwner
          reads VesselPlan as plan by vesselId
          require not (plan.owner == $identity.id)
        policy OwnerOrShared
          reads VesselPlan as plan by vesselId
          require plan.owner == $identity.id or plan.owner == "bob"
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
              query SignedInVessels => Vessel[]
                narrow SignedIn
              query GuestVessels => Vessel[]
                narrow Guest
              query SignedInOrSharedVessels => Vessel[]
                narrow SignedInOrShared
        """;

    const string CallerIdHook = """
        namespace Invoices.GeneratedPolicies;

        internal static partial class PolicyValues
        {
            static partial void ResolveCallerId(Cratis.Arc.Authorization.AuthorizationPolicyContext context, ref string? identifier)
            {
                if (context.Resource is Cratis.Arc.Queries.QueryContext query && context.ReceivedAt == query.ReceivedAt)
                {
                    identifier = context.Principal.FindFirst("fixture:owner")?.Value;
                }
            }
        }
        """;

    static readonly string[] _owners = ["alice", "bob"];
    LoadedSemanticModel _loaded = null!;
    SemanticWorld _world = null!;
    Assembly _assembly = null!;

    public static TheoryData<string, string?, string?, string?, string> Cases => new()
    {
        { "OwnVessels", "alice", null, "alice", "alice" },
        { "OwnVessels", "alice", "bob", "bob", "bob" },
        { "OwnVessels", "hook", null, "bob", "bob" },
        { "OtherVessels", "alice", null, "alice", "bob" },
        { "NotOwnVessels", "alice", null, "alice", "bob" },
        { "OwnOrSharedVessels", "alice", null, "alice", "alice,bob" },
        { "OwnVessels", "no-id", null, null, "" },
        { "OtherVessels", "blank-id", null, null, "" },
        { "OtherVessels", "blank-hook", null, null, "" },
        { "OtherVessels", "disagreeing-identities", null, null, "" },
        { "OtherVessels", "no-id", null, null, "" },
        { "NotOwnVessels", "no-id", null, null, "" },
        { "OwnOrSharedVessels", "no-id", null, null, "" },
        { "OwnVessels", null, null, null, "" },
        { "OtherVessels", null, null, null, "" },
        { "NotOwnVessels", null, null, null, "" },
        { "OwnOrSharedVessels", null, null, null, "" },
        { "OwnOrSharedVessels", "unsigned-alice", null, null, "" },
        { "OwnOrSharedVessels", "unsigned-secondary", null, null, "" },
        { "OwnVessels", "conflicting-ids", null, null, "" },
        { "SignedInVessels", "no-id", null, null, "alice,bob" },
        { "SignedInVessels", null, null, null, "" },
        { "GuestVessels", "no-id", null, null, "" },
        { "GuestVessels", null, null, null, "alice,bob" },
        { "SignedInOrSharedVessels", "no-id", null, null, "alice,bob" },
        { "SignedInOrSharedVessels", null, null, null, "bob" }
    };

    static ClaimsPrincipal? Principal(string? variant) => variant switch
    {
        null => null,
        "hook" => new(new ClaimsIdentity([new Claim("fixture:owner", "bob")], "fixture")),
        "no-id" => new(new ClaimsIdentity("fixture")),
        "blank-id" => new(new ClaimsIdentity([Identifier(" ")], "fixture")),
        "blank-hook" => new(new ClaimsIdentity([new Claim("fixture:owner", " "), Identifier("alice")], "fixture")),
        "disagreeing-identities" => new([new ClaimsIdentity([Identifier("alice")], "fixture"), new ClaimsIdentity([Identifier("bob")], "fixture")]),
        "unsigned-alice" => new(new ClaimsIdentity([Identifier("alice")])),
        "unsigned-secondary" => new([new ClaimsIdentity("fixture"), new ClaimsIdentity([Identifier("alice")])]),
        "conflicting-ids" => new(new ClaimsIdentity([Identifier("alice"), Identifier("bob")], "fixture")),
        var owner => new(new ClaimsIdentity([Identifier(owner)], "fixture"))
    };

    static Claim Identifier(string owner) => new(ClaimTypes.NameIdentifier, owner);

    void Establish()
    {
        _loaded = opaque_policy_model.Load(Source);
        var plan = opaque_policy_model.Plan(_loaded);
        plan.Diagnostics.ShouldBeEmpty();
        plan.Success.ShouldBeTrue();
        _assembly = RenderedOutput.Load(opaque_policy_model.Files(plan).Append(new RenderedFile("CallerIdHook.cs", CallerIdHook)));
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
    public async Task should_keep_the_same_rows_as_the_sandbox(string query, string? ambient, string? authorized, string? callerId, string expected)
    {
        var actual = await Narrow(query, Principal(ambient), Principal(authorized));
        var sandbox = InTheSandbox(query, authenticated: (authorized ?? ambient) is not (null or "unsigned-alice"), callerId);

        actual.ShouldEqualInAnyOrder(expected.Split(',', StringSplitOptions.RemoveEmptyEntries));
        actual.ShouldEqualInAnyOrder(sandbox);
    }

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

    string[] InTheSandbox(string query, bool authenticated, string? callerId)
    {
        var queryId = _loaded.Plan.Queries.Values.Single(candidate => candidate.Name == query).Id;
        var request = SemanticExecutionRequest.ForQueries([new(queryId, SemanticValue.Null)]) with
        {
            Caller = new SemanticCaller(authenticated, [], []) { Id = callerId }
        };
        var result = new SemanticEvaluator().Execute(_loaded.Plan, _world, request);
        result.ShouldBeOfExactType<SemanticAccepted>();
        return [.. ((SemanticAccepted)result).Queries.Single().Results.Select(row => ((SemanticTextValue)row.Key).Value)];
    }
}
#endif
