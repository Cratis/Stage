// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Semantics;
using NSubstitute;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CanonicalCorpusConformance;

public class when_refusing_a_role_sourced_identity_detail
{
    [Theory]
    [InlineData(ClaimTypes.Role)]
    [InlineData("HTTP://SCHEMAS.MICROSOFT.COM/WS/2008/06/IDENTITY/CLAIMS/ROLE")]
    public async Task should_refuse_a_role_sourced_read_in_both_targets(string claimType)
    {
        var (runtime, command, appender) = Create($"from claim \"{claimType}\"");
        var model = runtime.Plan.Model;
        var render = CratisRendering.Plan(model, runtime.Plan, new(ArtifactRenderScopeKind.Application, model.Application.Id), new("Projects", "Projects"));

        var result = Assert.IsType<SemanticUnsupported>(await Execute(runtime, command, new ClaimsIdentity([new(claimType, "ExampleRole")], "spec")));

        Assert.StartsWith("STAGE-ESM-016:", result.Details);
        Assert.Contains("department", result.Details);
        Assert.Contains(render.Diagnostics, diagnostic => diagnostic.Code == "STAGE-ESM-016" && diagnostic.Artifact == command.Id && diagnostic.Message.Contains("department", StringComparison.Ordinal));
        await NoAppend(appender);
    }

    static Task NoAppend(IAppendSemanticFacts appender) => appender.DidNotReceive().Append(Arg.Any<IReadOnlyList<SemanticFact>>(), Arg.Any<SemanticCommandOccurrence>());

    static Task<SemanticExecutionResult> Execute(ISemanticRuntime runtime, SemanticCommand command, ClaimsIdentity identity) => runtime.Execute(
        command,
        new Dictionary<string, JsonElement> { ["projectId"] = JsonSerializer.SerializeToElement("project") },
        new ClaimsPrincipal(identity),
        new(new DateTimeOffset(2026, 9, 24, 12, 30, 0, TimeSpan.Zero), "caller", "Caller", "caller-name"),
        false);

    static (ISemanticRuntime Runtime, SemanticCommand Command, IAppendSemanticFacts Appender) Create(string source)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Projects"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("projects"), "projects", "Projects.play", $$"""
            identity
              department String {{source}}

            module Projects
              feature Registration
                slice StateChange RegisterProject
                  command RegisterProject
                    projectId String identifier
                    produces ProjectRegistered
                      for projectId
                      department = $identity.department
                  event ProjectRegistered
                    department String
            """);
        var compilation = new SemanticModelCompiler().Compile("Projects", SemanticDocumentSet.Create([document], catalog));
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var plan = SemanticExecutionPlan.Compile(compilation.Value.Model).Plan;
        var appender = Substitute.For<IAppendSemanticFacts, ISemanticFactTail>();
        ((ISemanticFactTail)appender).Tail().Returns(ulong.MaxValue);
        return (SemanticRuntimeHosting.Create(plan, appender), plan.Commands.Values.Single(), appender);
    }
}
