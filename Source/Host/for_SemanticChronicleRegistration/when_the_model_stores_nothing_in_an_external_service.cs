// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticChronicleRegistration.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticChronicleRegistration;

public class when_the_model_stores_nothing_in_an_external_service : an_external_sink_store
{
    async Task Because()
    {
        Prepare(Source.Replace("        sink Customers\n", string.Empty, StringComparison.Ordinal));
        await SemanticChronicleRegistration.Register(_client, "External", new(_plan), Cratis.Stage.Host.SemanticSeedPlan.Empty, notes: _notes, externalSinks: _mirrors);
    }

    [Fact] void should_register_no_service() => _calls.ShouldBeEmpty();
}
