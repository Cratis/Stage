// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_translation_loses_a_choice_argument : given.a_localized_model
{
    const string Summary = "{count, plural, one {# invoice for {customer}} other {# invoices for {customer}}}";

    [Theory]
    [InlineData("Ingen fakturaer", "count", "customer")]
    [InlineData("{antall, plural, other {# fakturaer for {customer}}}", "count", "antall")]
    public void should_refuse_the_plan_and_name_each_missing_or_unknown_argument(string translation, string first, string second)
    {
        _plan = PlanInvoiceSummary(("en", Summary), ("nb", translation));

        _plan.Artifacts.ShouldBeEmpty();
        var errors = Errors(_plan, "STAGE-ESM-086");
        errors.Length.ShouldEqual(2);
        errors.All(error => error.Contains("'invoices.summary'", StringComparison.Ordinal) && error.Contains("'nb'", StringComparison.Ordinal)).ShouldBeTrue();
        Assert.Single(errors, error => error.Contains($"'{{{first}}}'", StringComparison.Ordinal));
        Assert.Single(errors, error => error.Contains($"'{{{second}}}'", StringComparison.Ordinal));
    }
}
