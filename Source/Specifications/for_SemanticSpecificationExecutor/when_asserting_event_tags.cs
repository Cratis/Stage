// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Specifications.Semantic;

namespace Cratis.Stage.Specifications.for_SemanticSpecificationExecutor;

public class when_asserting_event_tags : Specification
{
    [Theory]
    [InlineData("audit", "billing,audit", "audit,billing,audit", true)]
    [InlineData("audit", "billing", "audit,billing,audit", false)]
    [InlineData("audit", "billing,shipping", "audit,billing", false)]
    [InlineData("audit", "audit,billing", "audit,billing,audit", false)]
    [InlineData("audit", "billing,audit", "audit,billing", false)]
    [InlineData("audit", "shipping,audit", "audit,billing,audit", false)]
    [InlineData("", "", "", true)]
    [InlineData("", "audit", "", false)]
    [InlineData("audit", "billing", null, true)]
    public async Task should_check_the_exact_appended_tags_only_when_asserted(string contractTags, string productionTags, string? expectedTags, bool passes)
    {
        var result = await Run(Tags(contractTags, 8), Production(productionTags), Expectation(expectedTags));
        AssertOutcome(result, passes);
    }

    [Theory]
    [InlineData("billing", "audit", true, true)]
    [InlineData(null, "audit", true, true)]
    [InlineData("audit", "audit", true, false)]
    [InlineData("billing", "audit", false, false)]
    public async Task should_match_each_event_at_most_once_using_its_tags(string? first, string second, bool unordered, bool passes)
    {
        var expectations = (unordered ? "        then events in any order\n" : string.Empty) + Expectation(first) + Expectation(second);
        var result = await Run(string.Empty, Production("audit") + Production("billing"), expectations);
        AssertOutcome(result, passes);
    }

    static void AssertOutcome(SemanticSpecificationRunRecord result, bool passes) =>
        Assert.True(result.Outcome == (passes ? SemanticSpecificationOutcome.Passed : SemanticSpecificationOutcome.Failed),
            $"{result.Outcome}: {result.Unsupported?.Details} {string.Join(';', result.Failures)}");

    static string Production(string tags) => "        produces Recorded\n          for id\n          value = value\n" + Tags(tags, 10);

    static string Expectation(string? tags) => "        then Recorded\n          for \"one\"\n          value = \"same\"\n" +
        (tags is { Length: 0 } ? "          no tags\n" : Tags(tags, 10));

    static string Tags(string? tags, int indent) => string.IsNullOrEmpty(tags) ? string.Empty :
        string.Concat(tags.Split(',').Select(tag => $"{new string(' ', indent)}tag {tag}\n"));

    static async Task<SemanticSpecificationRunRecord> Run(string contractTags, string productions, string expectations)
    {
        var source = $$"""
            module Work
              feature Work
                slice StateChange Recording
                  command Record
                    id String identifier
                    value String
            {{productions.TrimEnd()}}
                  event Recorded
                    value String
            {{contractTags.TrimEnd()}}
                  specification ChecksTags
                    when Record
                      for "one"
                      id = "one"
                      value = "same"
            {{expectations.TrimEnd()}}
            """;
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("EventTags"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("tags"), "tags", "Tags.play", source);
        var compilation = new SemanticModelCompiler().Compile("EventTags", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(';', compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model).Plan;
        Assert.NotNull(plan);
        return Assert.Single((await new SemanticSpecificationExecutor().Run(plan, new([]), new())).Results);
    }
}
