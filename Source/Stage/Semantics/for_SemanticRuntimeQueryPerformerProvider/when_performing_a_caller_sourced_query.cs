// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Api;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Semantics.for_SemanticRuntimeQueryPerformerProvider;

public class when_performing_a_caller_sourced_query
{
    [Theory]
    [InlineData("id", ClaimTypes.NameIdentifier, true)]
    [InlineData("userName", "preferred_username", true)]
    [InlineData("id", null, false)]
    public async Task should_ignore_client_keys_and_require_the_caller(string member, string? claimType, bool authorized)
    {
        var source = $$"""
            module Accounts
              feature Directory
                slice StateView Profiles
                  readmodel Profile
                    reader String key
                  query MyProfile => Profile optional
                    by reader String from $identity.{{member}}
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Accounts"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("profiles"), "profiles", "Profiles.play", source);
        var compilation = new SemanticModelCompiler().Compile("Accounts", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model).Plan;
        var model = compilation.Value.Model.Application.Modules.Single().Features.Single().Slices.Single().ReadModels.Single();
        var world = SemanticWorld.Create([], [.. new[] { "alice", "bob" }.Select(reader =>
            new SemanticReadModelInstance(model.Id, SemanticValue.Text(reader), [new(model.Properties.Single().Id, SemanticValue.Text(reader))]))]);
        using var runtime = new SemanticRuntime(plan, Substitute.For<IAppendSemanticFacts>(), world);
        var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        if (claimType is not null) http.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(claimType, "alice")], "spec"));
        var provider = new SemanticRuntimeQueryPerformerProvider([runtime], [new DynamicTypeFactory()], [http]);
        var performer = Assert.Single(provider.Performers);
        var context = new QueryContext(performer.FullyQualifiedName, CorrelationId.NotSet, Paging.NotPaged, Sorting.None, new QueryArguments { ["reader"] = "bob" });

        Assert.Empty(performer.Parameters);
        Assert.Equal(authorized, performer.IsAuthorized(context));
        if (authorized)
        {
            var row = Assert.IsType<DynamicReadModel>(await performer.Perform(context), exactMatch: false);
            Assert.Equal("alice", row.Values["reader"].GetString());
        }
    }
}
