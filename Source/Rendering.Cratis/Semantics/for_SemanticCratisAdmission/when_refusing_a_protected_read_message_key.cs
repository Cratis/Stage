// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateChangeArtifactRenderer.when_rendering_protected_reads_with_an_authored_refusal.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticCratisAdmission;

public class when_refusing_a_protected_read_message_key
{
    [Theory]
    [InlineData(null, "STAGE-ESM-005")]
    [InlineData("accounts.other = \"Another message\"\n", "STAGE-ESM-018")]
    public void should_refuse_to_render_without_a_default_translation(string? catalog, string code)
    {
        var plan = a_protected_read.Plan("$strings.accounts.missing", catalog is null ? null : new Dictionary<string, string>
        {
            ["accounts.en.strings"] = catalog,
            ["accounts.nb.strings"] = "accounts.missing = \"Kontoen er borte.\"\n"
        });

        plan.Success.ShouldBeFalse();
        plan.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContain(code);
    }
}
