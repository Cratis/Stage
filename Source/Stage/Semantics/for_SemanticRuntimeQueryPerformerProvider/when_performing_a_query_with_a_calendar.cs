// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Api;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticRuntimeQueryPerformerProvider;

public class when_performing_a_query_with_a_calendar
{
    [Theory]
    [InlineData("\"Asia/Tokyo\"", "America/Los_Angeles", true)]
    [InlineData("from $context.timeZone", "America/Los_Angeles", false)]
    [InlineData("from $context.timeZone", null, false)]
    public async Task should_filter_on_the_local_date_or_reject_missing_context(string calendar, string? zone, bool include)
    {
        var source = $$"""
            time zone "UTC"
            module Work
              feature Tasks
                slice StateView List
                  readmodel TaskView
                    name String key
                    dueOn Date
                  query Overdue => TaskView[]
                    calendar {{calendar}}
                    filter dueOn < today
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Work"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("tasks"), "tasks", "Tasks.play", source);
        var compilation = new SemanticModelCompiler().Compile("Work", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model).Plan;
        var model = compilation.Value.Model.Application.Modules.Single().Features.Single().Slices.Single().ReadModels.Single();
        var key = SemanticValue.Text("invoice");
        var name = model.Properties.Single(property => property.Name == "name").Id;
        var dueOn = model.Properties.Single(property => property.Name == "dueOn").Id;
        var world = SemanticWorld.Create([], [new(model.Id, key, [new(name, key), new(dueOn, SemanticValue.Text("2026-01-01"))])]);
        var time = Substitute.For<TimeProvider>();
        time.GetUtcNow().Returns(new DateTimeOffset(2026, 1, 2, 0, 30, 0, TimeSpan.Zero));
        using var runtime = new SemanticRuntime(plan, Substitute.For<IAppendSemanticFacts>(), world) { Zones = new(zone, []), QueryTime = time };
        var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var provider = new SemanticRuntimeQueryPerformerProvider([runtime], [new DynamicTypeFactory()], [http]);
        var performer = provider.Performers.Single(performer => performer.Name == "Overdue");
        var context = new QueryContext(performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, []);

        if (zone is null)
        {
            await Assert.ThrowsAsync<SemanticQueryRejected>(async () => await performer.Perform(context));
        }
        else
        {
            var rows = Assert.IsType<object[]>(await performer.Perform(context));
            Assert.Equal(include ? 1 : 0, rows.Length);
        }
    }
}
