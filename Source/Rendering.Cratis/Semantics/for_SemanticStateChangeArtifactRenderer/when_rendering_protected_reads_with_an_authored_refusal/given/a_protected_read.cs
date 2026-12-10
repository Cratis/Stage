// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Cratis.Arc.Validation;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.CodeGeneration;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Cratis.Stage.Rendering.Cratis.for_CratisRenderer;
using OneOf;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateChangeArtifactRenderer.when_rendering_protected_reads_with_an_authored_refusal.given;

public class a_protected_read : Specification
{
    const string Source = """
        command reads protected
        module Accounts
          feature Closing
            slice StateChange Close
              event Opened
                name String
              event Closed
              command CloseAccount
                id String identifier
                reads Account message MESSAGE
                produces Closed
                  for id
            slice StateView Accounts
              readmodel Account
                id String key
                name String
              projection BuildAccount => Account
                from Opened
                  id = $eventSourceId
                  name = name
                remove with Closed
        """;

    internal static ArtifactRenderPlan Plan(string authoredMessage, IReadOnlyDictionary<string, string>? strings = null)
    {
        var model = invoice_model.Compile(Source.Replace("MESSAGE", authoredMessage, StringComparison.Ordinal));
        var profile = CratisRendering.CreateProfile(model.Application.Name, new("Accounts", "Accounts"), null, strings, strings is null ? null : "en");
        return new CratisArtifactRenderPlanner().Plan(new(
            model,
            SemanticExecutionPlan.Compile(model).Plan,
            profile,
            new(ArtifactRenderScopeKind.Application, model.Application.Id)));
    }

    protected static ValidationResult RefuseMissingInstance(ArtifactRenderPlan plan)
    {
        Assert.True(plan.Success, string.Join('\n', plan.Diagnostics));
        var source = plan.Artifacts.Where(artifact => artifact.RelativePath.EndsWith(".cs", StringComparison.Ordinal) && artifact.RelativePath != "Program.cs")
            .Select(artifact => new RenderedFile(artifact.RelativePath, Encoding.UTF8.GetString(artifact.Bytes.AsSpan())));
        var assembly = RenderedOutput.Load(source);
        var command = assembly.GetTypes().Single(type => type.Name == "CloseAccount");
        var result = command.GetMethod("Handle").Invoke(Activator.CreateInstance(command, "missing"), [null]);
        return Assert.IsType<ValidationResult>(((IOneOf)result).Value);
    }
}
