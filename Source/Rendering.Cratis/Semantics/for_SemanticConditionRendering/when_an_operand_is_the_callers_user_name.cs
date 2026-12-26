// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticConditionRendering;

// The operand carries neither a property nor a value, so code that did not know the member would compare with nothing. Calling the renderer directly
// skips the admission that already refuses the model.
public class when_an_operand_is_the_callers_user_name : Specification
{
    SemanticApplicationContext _context = null!;
    SemanticPolicy _policy = null!;
    SemanticReadScope _reads = null!;

    void Establish()
    {
        var model = invoice_model.Compile("""
            policy IsAuthor
              reads Article as article by slug
              require authenticated and article.author == $identity.id
            module Publishing
              feature Articles
                slice StateView Articles
                  readmodel Article
                    slug String key
                    author String
                  event ArticleWritten
                    author String
                  query ArticleBySlug => Article?
                    by slug String
                    authorize IsAuthor
                  projection BuildArticle => Article
                    from ArticleWritten
                      slug = $eventSourceId
                      author = author
            """);
        var options = new CratisRenderingOptions("Contracts", "Contracts");
        var request = new ArtifactRenderRequest(model, SemanticExecutionPlan.Compile(model).Plan!, CratisRendering.CreateProfile(model.Application.Name, options), new(ArtifactRenderScopeKind.Application, model.Application.Id));
        _context = new(request, options);
        _policy = model.Application.Policies.Single();
        _reads = new(_policy, _context, local => local);
    }

    [Theory]
    [InlineData(SemanticComparisonOperator.Equal)]
    [InlineData(SemanticComparisonOperator.NotEqual)]
    public void should_neither_admit_nor_render_the_comparison(SemanticComparisonOperator @operator)
    {
        var recorded = (SemanticStatePolicyCondition)((SemanticLogicalPolicyCondition)_policy.Condition).Right;
        var identifier = (SemanticComparison)recorded.Condition with { Operator = @operator };
        var userName = identifier with { Right = new SemanticConditionOperand(default, null) { CallerUserName = true } };

        SemanticConditionRendering.CanRender(identifier, [], _context, reads: _reads).ShouldBeTrue();
        SemanticConditionRendering.CanRender(userName, [], _context, reads: _reads).ShouldBeFalse();
        SemanticConditionRendering.CanRender(userName with { Left = userName.Right, Right = userName.Left }, [], _context, reads: _reads).ShouldBeFalse();
        SemanticConditionRendering.Render(identifier, Rendering()).ShouldContain("CallerId");
        Catch.Exception(() => SemanticConditionRendering.Render(userName, Rendering())).ShouldBeOfExactType<UnsupportedSemanticRendering>();
        Catch.Exception(() => SemanticConditionRendering.Render(userName with { Left = userName.Right, Right = userName.Left }, Rendering())).ShouldBeOfExactType<UnsupportedSemanticRendering>();
    }

    SemanticConditionRenderingContext Rendering() => new([], string.Empty, _context, Reads: _reads);
}
