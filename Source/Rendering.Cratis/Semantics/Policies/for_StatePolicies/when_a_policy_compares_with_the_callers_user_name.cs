// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using System.Reflection;
using System.Security.Claims;
using Cratis.Arc.Authorization;
using Cratis.Arc.Commands;
using Cratis.Arc.Queries;
using Cratis.Execution;
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Policies.for_StatePolicies;

public class when_a_policy_compares_with_the_callers_user_name : Specification
{
    const string Source = """
        concept ArticleSlug : String
        policy Rule
          reads Article as article by slug
          require REQUIREMENT
        module Publishing
          feature Articles
            slice StateChange EditArticle
              command EditArticle
                slug ArticleSlug identifier
                title String
                authorize Rule
                produces ArticleEdited
                  for slug
                  slug = slug
                  title = title
              event ArticleEdited
                slug ArticleSlug
                title String
            slice StateView Articles
              readmodel Article
                slug ArticleSlug key
                author String
              query ArticleBySlug => Article?
                by slug ArticleSlug
                authorize Rule
              event ArticleWritten
                author String
              projection BuildArticle => Article
                from ArticleWritten
                  slug = $eventSourceId
                  author = author
        """;

    [Theory]
    [InlineData("article.author == $identity.userName", true)]
    [InlineData("article.author != $identity.userName", false)]
    [InlineData("not (article.author == $identity.userName)", false)]
    [InlineData("article.author == $identity.userName or authenticated", true)]
    [InlineData("article.author == $identity.id or article.author == $identity.userName", true)]
    public async Task should_require_a_usable_user_name_for_commands_and_keyed_queries(string requirement, bool authorAllowed)
    {
        var loaded = opaque_policy_model.Load(Source.Replace("REQUIREMENT", requirement, StringComparison.Ordinal));
        var plan = opaque_policy_model.Plan(loaded);
        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        var assembly = opaque_policy_model.Compile(plan);
        var identifier = new Claim(ClaimTypes.NameIdentifier, "alice");
        var name = new Claim(ClaimTypes.Name, "alice");
        ClaimsIdentity[] identities =
        [
            new([identifier], "fixture"),
            new([identifier, name]),
            new([identifier, new Claim(ClaimTypes.Name, " "), new Claim("preferred_username", "alice")], "fixture"),
            new([identifier, name], "fixture")
        ];
        foreach (var identity in identities[..^1])
        {
            await AssertDecisions(assembly, loaded.Model, new(identity), expected: false);
        }
        await AssertDecisions(assembly, loaded.Model, new ClaimsPrincipal([identities[^1], new ClaimsIdentity([new Claim(ClaimTypes.Name, "bob")], "fixture")]), expected: false);
        await AssertDecisions(assembly, loaded.Model, new(identities[^1]), authorAllowed);
    }

    [Theory]
    [InlineData("userName \"alice\"")]
    [InlineData("authenticated\n          userName \" \"")]
    [InlineData("authenticated\n          userName \"\"")]
    public void should_skip_only_the_generated_specification_with_an_unusable_caller_name(string caller)
    {
        var fixture = """
                  specification RefusedFixture
                    given caller
                      CALLER
                    given readmodel Article
                      slug = "first"
                      author = "alice"
                    when EditArticle
                      slug = "first"
                      title = "Title"
                    then denied
            """.Replace("CALLER", caller, StringComparison.Ordinal);
        var source = Source.Replace("REQUIREMENT", "article.author == $identity.userName", StringComparison.Ordinal)
            .Replace("    slice StateView Articles", $"{fixture}\n    slice StateView Articles", StringComparison.Ordinal);
        var loaded = opaque_policy_model.Load(source);
        var plan = opaque_policy_model.Plan(loaded);
        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        var specification = loaded.Model.Application.Modules.Single().Features.Single().Slices.SelectMany(slice => slice.Specifications).Single();
        plan.Refusals.Single().Artifact.ShouldEqual(specification.Id);
        plan.Artifacts.Any(artifact => artifact.Sources.Contains(specification.Id)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("article.author == $identity.id")]
    [InlineData("article.author == $identity.id or article.author == $identity.userName")]
    public async Task should_not_substitute_the_name_for_the_identifier(string requirement)
    {
        var loaded = opaque_policy_model.Load(Source.Replace("REQUIREMENT", requirement, StringComparison.Ordinal));
        var plan = opaque_policy_model.Plan(loaded);
        Assert.True(plan.Success, opaque_policy_model.Errors(plan));
        var assembly = opaque_policy_model.Compile(plan);
        await AssertDecisions(assembly, loaded.Model, new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "fixture")), expected: false);
    }

    static async Task AssertDecisions(Assembly assembly, ExecutableSemanticModel model, ClaimsPrincipal principal, bool expected)
    {
        var slices = model.Application.Modules.Single().Features.Single().Slices;
        var command = slices.SelectMany(slice => slice.Commands).Single();
        var query = slices.SelectMany(slice => slice.Queries).Single();
        var type = assembly.GetTypes().Single(candidate => candidate.Name == "EditArticle");
        var slug = assembly.GetTypes().Single(candidate => candidate.Name == "ArticleSlug");
        var article = assembly.GetTypes().Single(candidate => candidate.Name == "Article");
        var key = Activator.CreateInstance(slug, "first");
        var constructor = type.GetConstructors().Single();
        var instance = constructor.Invoke([.. constructor.GetParameters().Select(parameter => parameter.ParameterType == slug ? key : "Title")]);
        var stored = CreateArticle(article, slug);
        var readModels = when_rendering_a_policy_that_decides_from_recorded_state.ReadModelsProxy.Create(article, stored, unreadable: false);
        var commandPolicy = (IAuthorizationPolicy)Activator.CreateInstance(assembly.GetTypes().Single(candidate => candidate.Name == policy_names.ClassOf(model, command.Id)), readModels)!;
        var queryPolicy = (IAuthorizationPolicy)Activator.CreateInstance(assembly.GetTypes().Single(candidate => candidate.Name == policy_names.ClassOf(model, query.Id)), readModels)!;
        var commandContext = new AuthorizationPolicyContext(principal, type, new CommandContext(CorrelationId.New(), type, instance, [], CommandContextValues.Empty)) { ReceivedAt = opaque_policy_model.Receipt };
        var queryArguments = new QueryArguments { ["slug"] = key! };
        var queryMethod = article.GetMethod("ArticleBySlug")!;
        var queryContext = new AuthorizationPolicyContext(principal, queryMethod, new QueryContext("ArticleBySlug", CorrelationId.New(), Paging.NotPaged, Sorting.None, queryArguments)) { ReceivedAt = opaque_policy_model.Receipt };
        (await commandPolicy.IsAuthorized(commandContext, CancellationToken.None)).ShouldEqual(expected);
        (await queryPolicy.IsAuthorized(queryContext, CancellationToken.None)).ShouldEqual(expected);
    }

    static object CreateArticle(Type article, Type slug)
    {
        var constructor = article.GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();
        var arguments = constructor.GetParameters().Select(parameter => parameter.ParameterType == slug ? Activator.CreateInstance(slug, "first") : "alice").ToArray();

        return constructor.Invoke(arguments);
    }
}
#endif
