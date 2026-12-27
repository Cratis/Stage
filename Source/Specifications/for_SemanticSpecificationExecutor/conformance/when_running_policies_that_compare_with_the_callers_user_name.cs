// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor.conformance;

// Only the author may edit an article, run by both engines: the author is admitted, someone else is denied, and a caller that cannot say who it is
// is denied, because a policy that cannot tell who is asking must not allow.
public class when_running_policies_that_compare_with_the_callers_user_name : Specification
{
    const string Source = """
        concept ArticleSlug : String
        policy IsAuthor
          reads Article as article by slug
          require article.author == $identity.userName
        module Publishing
          feature Articles
            slice StateChange EditArticle
              command EditArticle
                slug ArticleSlug identifier
                authorize IsAuthor
                produces ArticleEdited
                  for slug
                  slug = slug
              event ArticleEdited
                slug ArticleSlug
              specification TheAuthorMayEdit
                given caller
                  authenticated
                  userName "alice"
                given readmodel Article
                  slug = "a1"
                  author = "alice"
                when EditArticle
                  slug = "a1"
                then ArticleEdited
                  for "a1"
                  slug = "a1"
              specification SomeoneElseMayNot
                given caller
                  authenticated
                  userName "bob"
                given readmodel Article
                  slug = "a1"
                  author = "alice"
                when EditArticle
                  slug = "a1"
                then denied
              specification ACallerWithNoUserNameMayNot
                given caller
                  authenticated
                given readmodel Article
                  slug = "a1"
                  author = "alice"
                when EditArticle
                  slug = "a1"
                then denied
            slice StateView Articles
              readmodel Article
                slug ArticleSlug key
                author String
              query ArticleBySlug => Article?
                by slug ArticleSlug
                authorize IsAuthor
              specification TheAuthorMayRead
                given caller
                  authenticated
                  userName "alice"
                given ArticleWritten
                  for "a1"
                  author = "alice"
                then query ArticleBySlug
                  arguments
                    slug = "a1"
                  result
                    author = "alice"
              event ArticleWritten
                author String
              projection BuildArticle => Article
                from ArticleWritten
                  slug = $eventSourceId
                  author = author
        """;

    readonly List<string> _differences = [];
    int _executed;

    [Fact]
    public void should_run_every_specification() => _executed.ShouldEqual(4);

    [Fact]
    public void should_match_the_reference_for_every_plan() => Assert.True(_differences.Count == 0, string.Join(Environment.NewLine, _differences));

    [Theory]
    [InlineData("", "alice")]
    [InlineData("authenticated", " ")]
    [InlineData("authenticated", "")]
    public async Task should_refuse_unusable_user_name_fixtures_for_command_and_query(string authentication, string name)
    {
        var source = Source.Replace("authenticated\n          userName \"alice\"", $"{authentication}\n          userName \"{name}\"", StringComparison.Ordinal);
        var plan = Compile(source);
        var report = await new SemanticSpecificationExecutor().Run(plan, SemanticSpecificationSelection.All, new());
        string[] affectedNames = ["TheAuthorMayEdit", "TheAuthorMayRead"];
        var affected = report.Results.Where(result => affectedNames.Contains(result.Name, StringComparer.Ordinal)).ToArray();
        affected.Length.ShouldEqual(2);
        Assert.All(affected, result =>
        {
            result.Outcome.ShouldEqual(SemanticSpecificationOutcome.Unsupported);
            result.Unsupported!.Capability.ShouldEqual(StageExecutionCapability.Authorization);
        });
        report.Results.Single(result => result.Name == "ACallerWithNoUserNameMayNot").Outcome.ShouldEqual(SemanticSpecificationOutcome.Passed);
    }

    [Theory]
    [InlineData("alice", "a1")]
    [InlineData("bob", "b1")]
    [InlineData(null, null)]
    public async Task should_narrow_snapshot_results_to_rows_owned_by_the_caller(string? userName, string? slug)
    {
        var caller = userName is null ? string.Empty : $"        given caller\n          authenticated\n          userName \"{userName}\"\n";
        var results = slug is null ? string.Empty : $"\n          result\n            slug = \"{slug}\"\n            author = \"{userName}\"";
        var source = Source + "\n" + $$"""
                  query OwnedArticles => Article[]
                    filter author != "nobody"
                    narrow IsAuthor
                  specification OwnedArticlesOnly
            {{caller}}        given ArticleWritten
                      for "a1"
                      author = "alice"
                    given ArticleWritten
                      for "b1"
                      author = "bob"
                    then query OwnedArticles exactly{{results}}
            """;
        var plan = Compile(source);
        var specification = plan.Specifications.Values.Single(candidate => candidate.Name == "OwnedArticlesOnly");
        var reference = new SemanticSpecificationRunner().Run(plan, specification.Id);
        Assert.True(reference.Passed, string.Join(Environment.NewLine, reference.Failures));
        var report = await new SemanticSpecificationExecutor().Run(plan, SemanticSpecificationSelection.All, new());
        var result = report.Results.Single(candidate => candidate.Name == specification.Name);
        Assert.True(result.Outcome == SemanticSpecificationOutcome.Passed, result.Unsupported?.Details ?? string.Join(Environment.NewLine, result.Failures));
    }

    protected async Task Because()
    {
        var plan = Compile(Source);
        var report = await new SemanticSpecificationExecutor().Run(plan, SemanticSpecificationSelection.All, new());
        foreach (var specification in plan.Specifications.Values)
        {
            var reference = new SemanticSpecificationRunner().Run(plan, specification.Id);
            var result = report.Results.Single(candidate => candidate.Name == specification.Name);
            _executed++;
            if (!reference.Passed || result.Outcome != SemanticSpecificationOutcome.Passed)
            {
                _differences.Add($"{specification.Name}: reference {reference.Execution.Kind}/{reference.Passed} {string.Join(';', reference.Failures)}; Stage {result.Outcome} {result.Unsupported?.Details} {string.Join(';', result.Failures)}");
            }
        }
    }

    static SemanticExecutionPlan Compile(string source)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Publishing"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("articles"), "articles", "Articles.play", source);
        var compilation = new SemanticModelCompiler().Compile("Publishing", SemanticDocumentSet.Create([document], catalog));
        compilation.Success.ShouldBeTrue();
        return SemanticExecutionPlan.Compile(compilation.Value!.Model).Plan!;
    }
}
