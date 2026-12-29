// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Diagnostics;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration;

public class when_the_kernel_refuses_an_external_service : an_external_sink_store
{
    async Task Because()
    {
        Prepare(Source, kernelRefusesExternalServices: true);
        await SemanticChronicleRegistration.Register(_client, "External", new(_plan), Cratis.Stage.Host.SemanticSeedPlan.Empty, notes: _notes, externalSinks: _mirrors);
    }

    [Fact] void should_not_register_the_read_model_without_its_service() => _readModels.ShouldBeEmpty();
    [Fact] void should_keep_the_sandbox_running_and_report_the_refusal_as_a_warning() => (_notes.Single().Code, _notes.Single().Severity).ShouldEqual((SemanticChronicleRegistration.ExternalSinkRefused, DiagnosticSeverity.Warning));
}
