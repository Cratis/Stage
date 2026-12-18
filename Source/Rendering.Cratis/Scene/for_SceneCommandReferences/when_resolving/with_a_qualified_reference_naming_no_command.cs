// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Specifications;
using Cratis.Stage.Contracts.Rendering;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Scene.for_SceneCommandReferences.when_resolving;

public class with_a_qualified_reference_naming_no_command : given.two_modules_sharing_a_command_name
{
    void Because() => Resolve(InvoicingScreen(Component("core:action", "Refunds.Issue")));

    [Fact]
    void should_refuse_the_reference() =>
        _diagnostics.Exists(diagnostic => diagnostic.Code == SceneCommandReferences.AmbiguousReferenceCode && diagnostic.Severity == ArtifactRenderDiagnosticSeverity.Error && diagnostic.Message.Contains("'Refunds.Issue'", StringComparison.Ordinal)).ShouldBeTrue();
}
#endif
