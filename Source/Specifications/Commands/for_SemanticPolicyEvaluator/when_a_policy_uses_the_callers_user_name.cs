// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

namespace Cratis.Stage.Specifications.Commands.for_SemanticPolicyEvaluator;

// Admission refuses the caller's user name (Cratis/Stage#1547). These call the evaluator directly, so a policy that slips past admission still denies.
public class when_a_policy_uses_the_callers_user_name : Specification
{
    // Every condition holds for a caller whose detail is the recorded author, or somebody else where the condition asks for that.
    [Theory]
    [InlineData("article.author == {0}", "alice")]
    [InlineData("article.author != {0}", "bob")]
    [InlineData("not (article.author == {0})", "bob")]
    [InlineData("not (article.author != {0})", "alice")]
    [InlineData("authenticated or article.author == {0}", "bob")]
    [InlineData("article.author == {0} or authenticated", "bob")]
    [InlineData("article.author == $identity.id or article.author == {0}", "alice")]
    public void should_deny_where_the_same_policy_on_the_identifier_allows(string condition, string caller)
    {
        Allows(condition, "$identity.id", caller).ShouldBeTrue();
        Allows(condition, "$identity.userName", caller).ShouldBeFalse();
    }

    static bool Allows(string condition, string detail, string caller)
    {
        var source = $$"""
            policy IsAuthor
              reads Article as article by slug
              require {{condition.Replace("{0}", detail, StringComparison.Ordinal)}}
            module Publishing
              feature Articles
                slice StateChange EditArticle
                  command EditArticle
                    slug String identifier
                    authorize IsAuthor
                    produces ArticleEdited
                      for slug
                      slug = slug
                  event ArticleEdited
                    slug String
                  specification TheAuthorMayEdit
                    given caller
                      authenticated
                      id "{{caller}}"
                      userName "{{caller}}"
                    given readmodel Article
                      slug = "a1"
                      author = "alice"
                    when EditArticle
                      slug = "a1"
                    then ArticleEdited
                      for "a1"
                      slug = "a1"
                slice StateView Articles
                  readmodel Article
                    slug String key
                    author String
                  event ArticleWritten
                    author String
                  projection BuildArticle => Article
                    from ArticleWritten
                      slug = $eventSourceId
                      author = author
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Publishing"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("articles"), "articles", "Articles.play", source);
        var compilation = new SemanticModelCompiler().Compile("Publishing", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics.Select(diagnostic => $"{diagnostic.Code} {diagnostic.Message}")));
        var plan = SemanticExecutionPlan.Compile(compilation.Value!.Model).Plan!;
        var specification = plan.Specifications.Values.Single();
        var command = plan.Commands.Values.Single();

        return SemanticPolicyEvaluator.Allows(
            command.Authorization,
            plan,
            specification.GivenCaller,
            SemanticPolicyEvaluator.Principal(specification.GivenCaller!),
            command,
            specification,
            readModel => specification.GivenReadModels.Where(given => given.ReadModel == readModel).Select(given => new SemanticReadModelInstance(given.ReadModel, given.Key, given.Values)));
    }
}
