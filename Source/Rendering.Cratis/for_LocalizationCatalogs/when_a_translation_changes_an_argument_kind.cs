// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_translation_changes_an_argument_kind : given.a_localized_model
{
    [Theory]
    [InlineData("{count, plural, other {# invoices}}", "{count} fakturaer")]
    [InlineData(
        "{status, select, other {{count, select, other {Many invoices}}}}",
        "{status, select, other {{count, selectordinal, other {Faktura nr. #}}}}")]
    public void should_refuse_the_plan_and_locate_the_argument(string english, string translation)
    {
        _plan = PlanInvoiceSummary(("en", english), ("nb", translation));

        _plan.Artifacts.ShouldBeEmpty();
        var error = Assert.Single(Errors(_plan, "STAGE-ESM-086"));
        error.ShouldContain("'invoices.summary'");
        error.ShouldContain("'nb'");
        error.ShouldContain("'{count}'");
    }
}
