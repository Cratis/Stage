// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Scene.for_SceneCommandReferences.when_resolving;

public class with_a_qualified_reference_naming_no_command_of_a_dotted_shared_name : given.two_modules_sharing_a_command_name
{
    // Direct ESM admits a command name holding a full stop; both modules declare 'Issue.V2'.
    protected override ExecutableSemanticModel Model()
    {
        var model = invoice_model.Compile(Source("Issue", "Issue"));
        var application = model.Application with { Modules = [.. model.Application.Modules.Select(module => module with { Features = [.. module.Features.Select(Rename)] })] };
        return ExecutableSemanticModel.Create(model.LanguageVersion, model.SemanticVersion, application);
    }

    void Because() => Resolve(InvoicingScreen(Component("core:action", "Refunds.Issue.V2")));

    [Fact]
    void should_refuse_the_reference() =>
        _diagnostics.Exists(diagnostic => diagnostic.Code == SceneCommandReferences.AmbiguousReferenceCode && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Message.Contains("'Refunds.Issue.V2'", StringComparison.Ordinal)).ShouldBeTrue();

    static SemanticFeature Rename(SemanticFeature feature) => feature with
    {
        Slices = [.. feature.Slices.Select(slice => slice with { Commands = [.. slice.Commands.Select(command => command with { Name = "Issue.V2" })] })],
        Features = [.. feature.Features.Select(Rename)]
    };
}
#endif
