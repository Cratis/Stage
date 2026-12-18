// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.when_planning_commands_across_modules;

public class with_a_name_equal_to_a_qualified_key : two_modules_declaring_commands
{
    const string Ledger = """
        module Ledger
          feature Entries
            slice StateChange PostEntry
              command PostEntry
                entryId String identifier
                amount String
                produces EntryPosted
                  for entryId
                  amount = amount
              event EntryPosted
                amount String
        """;

    ArtifactRenderPlan _plan = null!;

    // Direct ESM admits a full stop in a name, so a command can be named exactly as a shared command's qualified key.
    void Establish()
    {
        var compiled = invoice_model.Compile($"{Source("Issue", "Issue")}\n{Ledger}");
        _model = ExecutableSemanticModel.Create(compiled.LanguageVersion, compiled.SemanticVersion, compiled.Application with
        {
            Modules = [.. compiled.Application.Modules.Select(module => module.Name != "Ledger" ? module : module with
            {
                Features = [.. module.Features.Select(feature => feature with
                {
                    Slices = [.. feature.Slices.Select(slice => slice with { Commands = [.. slice.Commands.Select(command => command with { Name = BillingKey })] })]
                })]
            })]
        });
    }

    void Because() => _plan = invoice_model.Plan(_model);

    [Fact] void should_not_be_publishable() => _plan.Success.ShouldBeFalse();
    [Fact] void should_refuse_the_shared_key() => _plan.Diagnostics.Any(diagnostic => diagnostic.Code == "STAGE-SCREEN-009" && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Message.Contains($"'{BillingKey}'", StringComparison.Ordinal)).ShouldBeTrue();
    [Fact] void should_not_publish_shared_ui() => _plan.Artifacts.Any(artifact => artifact.RelativePath == "src/bindings.ts").ShouldBeFalse();
}
#endif
