// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.Validation;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateChangeArtifactRenderer.when_rendering_protected_reads_with_an_authored_refusal;

public class with_a_message : given.a_protected_read
{
    ValidationResult _refusal = null!;

    void Because() => _refusal = RefuseMissingInstance(Plan("\"Account is gone.\""));

    [Fact] void should_return_the_authored_validation_error() => _refusal.Message.ShouldEqual("Account is gone.");
}
