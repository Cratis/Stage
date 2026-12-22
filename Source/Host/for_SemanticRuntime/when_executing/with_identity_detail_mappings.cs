// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Claims;
using System.Text.Json;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Stage.Host.for_SemanticRuntime.given;
using Cratis.Stage.Semantics;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticRuntime.when_executing;

public class with_identity_detail_mappings
{
    [Fact]
    public async Task should_append_each_callers_claim()
    {
        var (runtime, command, appender) = Create("from claim \"department\"");
        AssertAccepted(await Execute(runtime, command, new ClaimsIdentity([new("Department", "North")], "spec")));
        AssertAccepted(await Execute(runtime, command, new ClaimsIdentity([new("department", "South")], "spec")));

        Assert.Equal<SemanticValue>([SemanticValue.Text("North"), SemanticValue.Text("South")], appender.Facts.Select(fact => Assert.Single(fact.Values).Value));
    }

    [Fact]
    public async Task should_not_append_when_a_required_claim_is_absent()
    {
        var (runtime, command, appender) = Create("from claim \"department\"");

        var result = Assert.IsType<SemanticRejected>(await Execute(runtime, command, new ClaimsIdentity([], "spec")));

        Assert.Equal(SemanticRejectionCategory.Validation, result.Category);
        Assert.Empty(appender.Facts);
    }

    [Fact]
    public async Task should_refuse_a_code_sourced_read()
    {
        var (runtime, command, appender) = Create("\n    ```csharp\n    return \"North\";\n    ```");

        var result = Assert.IsType<SemanticUnsupported>(await Execute(runtime, command, new ClaimsIdentity([], "spec")));

        Assert.StartsWith("STAGE-ESM-016:", result.Details);
        Assert.Empty(appender.Facts);
    }

    static void AssertAccepted(SemanticExecutionResult result) =>
        Assert.True(result is SemanticAccepted, result is SemanticUnsupported unsupported ? unsupported.Details : $"Expected acceptance, got {result.GetType().Name}.");

    static Task<SemanticExecutionResult> Execute(ISemanticRuntime runtime, SemanticCommand command, ClaimsIdentity identity) => runtime.Execute(
        command,
        new Dictionary<string, JsonElement> { ["projectId"] = JsonSerializer.SerializeToElement("project") },
        new ClaimsPrincipal(identity),
        new(new DateTimeOffset(2026, 9, 24, 12, 30, 0, TimeSpan.Zero), "caller", "Caller", "caller-name"),
        false);

    static (ISemanticRuntime Runtime, SemanticCommand Command, a_semantic_fact_log Appender) Create(string source)
    {
        var catalog = SemanticIdentityCatalog.Empty(ApplicationIdentity.Create("Projects"));
        var document = SemanticSourceDocument.Create(catalog.ResolveDocument("projects"), "projects", "Projects.play", $$"""
            identity
              department String{{(source.StartsWith('\n') ? string.Empty : " ")}}{{source}}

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
        var appender = new a_semantic_fact_log();
        return (appender.Runtime(plan, SemanticWorld.Empty), plan.Commands.Values.Single(), appender);
    }
}
