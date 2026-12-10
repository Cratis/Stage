// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.Arc.Validation;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_SemanticStateChangeArtifactRenderer.when_rendering_protected_reads_with_an_authored_refusal;

public class with_a_strings_key_message : given.a_protected_read
{
    ValidationResult _refusal = null!;

    void Because()
    {
        var plan = Plan("$strings.accounts.missing", new Dictionary<string, string>
        {
            ["accounts.en.strings"] = "accounts.missing = \"Account is gone.\"\n",
            ["accounts.nb.strings"] = "accounts.missing = \"Kontoen er borte.\"\n"
        });
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("nb");
            _refusal = RefuseMissingInstance(plan);
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }
    }

    [Fact] void should_return_the_message_in_the_active_locale() => _refusal.Message.ShouldEqual("Kontoen er borte.");
    [Fact] void should_preserve_the_key_for_clients() => _refusal.State.ShouldEqual("$strings.accounts.missing");
}
