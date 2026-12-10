// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Semantics;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticGraphBrowser;

public class when_reading_a_graph : Specification
{
    const string Ada = "6fa459ea-ee8a-4ca4-894e-db77e160355e";
    const string Bob = "7fa459ea-ee8a-4ca4-894e-db77e160355e";
    const string Engineering = "0f8fad5b-d9cb-469f-a165-70867728950e";

    const string Source = """
        concept PersonId   : Uuid
        concept GroupId    : Uuid
        concept PersonName : String
        concept GroupName  : String

        module Organization
          feature Chart
            slice StateView OrganizationChart
              event PersonRegistered
                name PersonName
              event PersonRemoved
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
                  remove with PersonRemoved key $eventSourceId detach
                node Group
                  from GroupCreated key $eventSourceId
                    groupId = $eventSourceId
                    name    = name
                edge MEMBER_OF
                  from MemberAdded source $eventSourceId target groupId
        """;

    SemanticRuntime _runtime = null!;
    WebApplication _app = null!;
    HttpClient _client = null!;
    bool _ready = true;
    SemanticGraphReadBack? _graph;
    SemanticGraphReadBack? _undeclared;
    HttpStatusCode _status;
    JsonElement _body;
    HttpStatusCode _unknownStatus;
    HttpStatusCode _loadingStatus;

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
                Fact("MemberAdded", Ada, ("groupId", SemanticValue.Text(Engineering))),
                Fact("PersonRemoved", Ada)
            ],
            []);

        _runtime = new SemanticRuntime(plan, Substitute.For<IAppendSemanticFacts>(), world);
        _graph = await _runtime.Graph("Organization");
        _undeclared = await _runtime.Graph("Unknown");

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _app = builder.Build();
        SemanticGraphBrowser.Map(_app, _runtime, () => _ready);
        await _app.StartAsync();
        _client = new HttpClient { BaseAddress = new Uri(_app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()) };
    }

    async Task Because()
    {
        using var response = await _client.GetAsync("/stage/graphs/Organization");
        _status = response.StatusCode;
        _body = JsonElement.Parse(await response.Content.ReadAsStringAsync());
        using var unknown = await _client.GetAsync("/stage/graphs/Unknown");
        _unknownStatus = unknown.StatusCode;
        _ready = false;
        using var loading = await _client.GetAsync("/stage/graphs/Organization");
        _loadingStatus = loading.StatusCode;
    }

    async Task Destroy()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact] void should_keep_the_nodes_that_were_not_removed() => _graph!.Nodes.Select(node => (node.Label, node.Key)).ShouldContainOnly([("Group", Engineering), ("Person", Bob)]);
    [Fact] void should_detach_the_edges_of_the_removed_node() => _graph!.Edges.ShouldBeEmpty();
    [Fact] void should_not_read_back_a_graph_that_is_not_declared() => _undeclared.ShouldBeNull();
    [Fact] void should_answer_ok_for_a_declared_graph() => _status.ShouldEqual(HttpStatusCode.OK);
    [Fact] void should_serve_the_nodes_ordered() => _body.GetProperty("nodes").EnumerateArray().Select(node => node.GetProperty("key").GetString()).ShouldEqual([Engineering, Bob]);
    [Fact] void should_answer_not_found_for_an_unknown_graph() => _unknownStatus.ShouldEqual(HttpStatusCode.NotFound);
    [Fact] void should_answer_loading_before_the_runtime_is_ready() => _loadingStatus.ShouldEqual(HttpStatusCode.ServiceUnavailable);
}
