// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Lifecycles.for_LifecycleAdmission.given;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.Lifecycles.for_SemanticLifecycleArtifactRenderer;

public class when_rendering_a_decision_and_a_persona_approval : Specification
{
    ArtifactRenderPlan _plan = null!;
    ArtifactRenderPlan _policyApprover = null!;

    void Because()
    {
        _plan = Plan(Source("Controller"));
        _policyApprover = Plan(Source("IsController"));
    }

    static string Source(string approver)
    {
        var source = "authentication\n  provider GitHub\n" + a_lifecycle_source.RenderableSource;
        var pause = "  wait Pause for 2 days\n    resumed -> Await";
        var index = source.IndexOf(pause, StringComparison.Ordinal);
        Assert.True(index >= 0, "The renderable source no longer has the Pause wait.");
        source = source.Replace(pause, "  wait Pause for 2 days\n    resumed -> Check\n  decide Check when overdue == true\n    \"chase\" -> Await\n    \"settled\" -> Done\n  approval Approve by " + approver + " expires after 1 day\n    approved -> Write\n    rejected -> Done\n    expired -> Write", StringComparison.Ordinal);
        return source.Replace("failed -> Done\n  wait Pause", "failed -> Approve\n  wait Pause", StringComparison.Ordinal);
    }

    static ArtifactRenderPlan Plan(string source)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("InvoiceModel"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("invoices"), "invoices", "Invoices.play", source);
        var compilation = new SemanticModelCompiler().Compile("InvoiceModel", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join("; ", compilation.Diagnostics.Select(_ => $"{_.Code}: {_.Message}")));
        return new CratisArtifactRenderPlanner().Plan(new(
            compilation.Value!.Model,
            SemanticExecutionPlan.Compile(compilation.Value.Model, []).Plan!,
            CratisRendering.WithRealization(CratisRendering.CreateProfile(compilation.Value.Model.Application.Name, new("InvoiceApp", "Invoices")), compilation.Value),
            new(ArtifactRenderScopeKind.Application, compilation.Value.Model.Application.Id)));
    }

    string Text(string path) => Encoding.UTF8.GetString(_plan.Artifacts.Single(artifact => artifact.RelativePath == path).Bytes.AsSpan());

    [Fact] void should_plan_the_application() => Assert.True(_plan.Success, string.Join(Environment.NewLine, _plan.Diagnostics.Select(diagnostic => $"{diagnostic.Code} {diagnostic.Severity}: {diagnostic.Message}")));
    [Fact] void should_render_the_decision_as_a_performer() => Text("Lifecycles/WorkflowDecisions.cs").ShouldContain("model.Overdue == true");
    [Fact] void should_route_the_decision_through_its_outlets() => Text("Lifecycles/WorkflowDecisions.cs").ShouldContain("? \"chase\" : \"settled\"");
    [Fact] void should_authorize_the_approval_command_by_the_persona() => Text("Lifecycles/WorkflowApprovals.cs").ShouldContain("Personas.Holds(context.Principal, \"Controller\")");
    [Fact] void should_render_the_approval_command() => Text("Lifecycles/WorkflowApprovals.cs").ShouldContain("record DecideCollectApproveApproval(string Subject, bool Approved)");
    [Fact] void should_render_the_pending_approvals_query() => Text("Lifecycles/WorkflowApprovals.cs").ShouldContain("Task<IEnumerable<PendingWorkflowApproval>> Pending(");
    [Fact] void should_compile_without_errors() => RenderedOutput.Errors([.. _plan.Artifacts
        .Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs")
        .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())))]).ShouldBeEmpty();
    [Fact] void should_refuse_an_approver_that_is_a_policy() => _policyApprover.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-LIFECYCLE-010" && diagnostic.Message.Contains("persona only", StringComparison.Ordinal)).ShouldBeTrue();
}
