// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using Cratis.Specifications;
using Cratis.Stage.Contracts.Semantics;
using Cratis.Stage.Rendering.Cratis.Realization;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_RuntimeConfigurationFiles;

public class when_rendering_the_environment_with_rehearsal_setting_keys : Specification
{
    JsonArray _keys = null!;

    void Because()
    {
        var realization = ApplicationRealization.None with
        {
            Environment =
            [
                new("rehearsals.Staging.systems.PartnerApi.apiKey", true),
                new("rehearsals.Staging.secrets.PartnerKey", true)
            ]
        };
        _keys = JsonNode.Parse(RuntimeConfigurationFiles.Environment(realization, "Partners"))!["keys"]!.AsArray();
    }

    [Fact] void should_target_the_application() => Entry("rehearsals.Staging.systems.PartnerApi.apiKey")["target"]!.GetValue<string>().ShouldEqual("application");
    [Fact] void should_bind_the_value_over_the_production_key() => Entry("rehearsals.Staging.systems.PartnerApi.apiKey")["configuration"]!.GetValue<string>().ShouldEqual("rehearsals:Staging:systems:PartnerApi:apiKey");
    [Fact] void should_keep_it_secret() => Entry("rehearsals.Staging.systems.PartnerApi.apiKey")["secret"]!.GetValue<bool>().ShouldBeTrue();
    [Fact] void should_not_bind_a_key_that_is_not_a_system_setting() => Entry("rehearsals.Staging.secrets.PartnerKey").ContainsKey("configuration").ShouldBeFalse();

    JsonObject Entry(string key) => _keys.Single(entry => entry!["key"]!.GetValue<string>() == key)!.AsObject();
}
