// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_LocalizationCatalogs;

public class when_a_translation_uses_different_plural_categories : given.a_localized_model
{
    void Because() => _plan = PlanInvoiceSummary(
        ("en", "{count, plural, one {# invoice for {customer}} other {# invoices for {customer}}}"),
        ("pl", "{count, plural, one {# faktura} few {# faktury} many {# faktur} other {# faktury dla {customer}}}"));

    [Fact] void should_admit_the_translation() => _plan.Success.ShouldBeTrue();
}
