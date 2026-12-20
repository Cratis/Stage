// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Api;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticRuntimeQueryPerformerProvider;

public class when_performing_graph_queries_without_neo4j : Specification
{
    const string Ada = "6fa459ea-ee8a-4ca4-894e-db77e160355e";
    const string Bob = "7fa459ea-ee8a-4ca4-894e-db77e160355e";
    const string Engineering = "0f8fad5b-d9cb-469f-a165-70867728950e";
    const string Design = "1f8fad5b-d9cb-469f-a165-70867728950e";
    const string Empty = "2f8fad5b-d9cb-469f-a165-70867728950e";

    const string Source = """
        command reads protected

        concept PersonId   : Uuid
        concept GroupId    : Uuid
        concept PersonName : String
        concept GroupName  : String

        type MemberSummary
          id   PersonId
          name PersonName optional

        module Organization
          feature Chart
            slice StateView OrganizationChart
              event PersonRegistered
                name PersonName
              event GroupCreated
                name GroupName
              event MemberAdded
                groupId GroupId

              graph Organization
                node Person
                  personId PersonId key
                  name     PersonName
                node Group
                  groupId GroupId key
                  name    GroupName
                edge MEMBER_OF source Person target Group

              projection OrganizationChart => graph Organization
                node Person
                  from PersonRegistered key $eventSourceId
                    personId = $eventSourceId
                    name     = name
                node Group
                  from GroupCreated key $eventSourceId
                    groupId = $eventSourceId
                    name    = name
                edge MEMBER_OF
                  from MemberAdded source $eventSourceId target groupId

              readmodel Membership
                personId PersonId key
                person   PersonName
                group    GroupName

              readmodel GroupWithMembers
                id      GroupId key
                name    GroupName optional
                members MemberSummary[]

              query MembersOf => Membership[] graph Organization
                filter groupId GroupId optional
                match person:Person -link:MEMBER_OF-> group:Group
                where group.groupId = $groupId
                return
                  personId = person.personId
                  person   = person.name
                  group    = group.name

              query GroupsWithMembers => GroupWithMembers[] graph Organization
                match group:Group
                return
                  id      = group.groupId
                  name    = group.name
                  members = collect group <-membership:MEMBER_OF- member:Person
                    id   = member.personId
                    name = member.name
        """;

    SemanticRuntimeQueryPerformerProvider _provider = null!;
    IHttpContextAccessor _http = null!;
    DynamicReadModel[] _narrowed = [];
    DynamicReadModel[] _everyone = [];
    DynamicReadModel[] _groups = [];

    async Task Establish()
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Organization"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("organization"), "organization", "Organization.play", Source);
        var compilation = new SemanticModelCompiler().Compile("Organization", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics.Select(diagnostic => diagnostic.Message)));
        var compiled = SemanticExecutionPlan.Compile(compilation.Value.Model, []);
        Assert.True(compiled.Success, string.Join("; ", compiled.Issues.Select(issue => issue.Details)));
        var plan = compiled.Plan;
        var application = plan.Model.Application;

        SemanticFact Fact(string name, string source, params (string Property, SemanticValue Value)[] values)
        {
            var @event = application.Modules.SelectMany(module => module.Features).SelectMany(feature => feature.Slices).SelectMany(slice => slice.Events).Single(candidate => candidate.Name == name);
            var destination = SemanticValue.Text(source);
            return new SemanticFact(@event.Id, destination, [.. values.Select(value => new SemanticPropertyValue(@event.Properties.Single(property => property.Name == value.Property).Id, value.Value))])
            {
                Context = new SemanticEventContext(new SemanticEventSourceIdentity(SemanticTypeReference.ForPrimitive(SemanticPrimitiveType.Uuid), destination)),
                Occurred = DateTimeOffset.UnixEpoch
            };
        }

        var world = SemanticWorld.Create(
            [
                Fact("PersonRegistered", Ada, ("name", SemanticValue.Text("Ada"))),
                Fact("PersonRegistered", Bob, ("name", SemanticValue.Text("Bob"))),
                Fact("GroupCreated", Engineering, ("name", SemanticValue.Text("Engineering"))),
                Fact("GroupCreated", Design, ("name", SemanticValue.Text("Design"))),
                Fact("GroupCreated", Empty, ("name", SemanticValue.Text("Empty"))),
                Fact("MemberAdded", Ada, ("groupId", SemanticValue.Text(Engineering))),
                Fact("MemberAdded", Bob, ("groupId", SemanticValue.Text(Design)))
            ],
            []);

        var runtime = new SemanticRuntime(plan, Substitute.For<IAppendSemanticFacts>(), world);
        _http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        _provider = new([runtime], [new DynamicTypeFactory()], [_http]);
        _narrowed = await Perform("MembersOf", new QueryArguments { ["groupId"] = Engineering });
        _everyone = await Perform("MembersOf", []);
        _groups = await Perform("GroupsWithMembers", []);
    }

    [Fact] void should_serve_the_flat_query() => _provider.Performers.Select(performer => performer.Name.Value).ShouldContain("MembersOf");
    [Fact] void should_serve_the_collecting_query() => _provider.Performers.Select(performer => performer.Name.Value).ShouldContain("GroupsWithMembers");
    [Fact] void should_narrow_the_flat_query_by_its_argument() => _narrowed.Select(row => row.Values["person"].GetString()).ShouldContainOnly("Ada");
    [Fact] void should_return_every_row_when_the_argument_is_omitted() => _everyone.Select(row => row.Values["person"].GetString()).ShouldContainOnly("Ada", "Bob");
    [Fact] void should_return_a_row_for_every_root_of_the_collecting_query() => _groups.Length.ShouldEqual(3);

    [Fact]
    void should_nest_the_rows_reached_and_an_empty_list_when_nothing_is_reached() =>
        _groups.OrderBy(row => row.Values["name"].GetString(), StringComparer.Ordinal)
            .Select(row => row.Values["members"].GetArrayLength()).ShouldEqual([1, 0, 1]);

    async Task<DynamicReadModel[]> Perform(string name, QueryArguments arguments)
    {
        var performer = _provider.Performers.Single(candidate => candidate.Name == name);
        var result = await performer.Perform(new QueryContext(performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, arguments));
        return [.. ((IEnumerable<object>)result!).Cast<DynamicReadModel>()];
    }
}
