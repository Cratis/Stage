// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.Published.for_PublishedOptions;

[PerFactSpecificationLifecycle]
public class when_the_grain_database_name_is_invalid : a_published_configuration
{
    [Theory]
    [InlineData('a', 70)]
    [InlineData('é', 30)]
    void should_refuse_a_derived_name_that_exceeds_the_byte_limit(char character, int count)
    {
        var refusal = Assert.Throws<PublishedModeRefused>(() => Options().GrainStorageFor(new string(character, count)));
        refusal.Message.ShouldContain("Stage:Orleans:DatabaseName");
        Assert.DoesNotContain(_values["Stage:Published:Storage:ConnectionString"]!, refusal.Message);
    }

    [Fact]
    void should_report_a_configured_name_with_an_invalid_character()
    {
        _values["Stage:Orleans:DatabaseName"] = "shop.workflows";
        var refusal = Assert.Throws<PublishedModeRefused>(() => Options().EnsureComplete());
        refusal.Message.ShouldContain("Stage:Orleans:DatabaseName");
    }

    [Fact]
    void should_not_print_the_connection_string()
    {
        _values["Stage:Orleans:DatabaseName"] = "shop.workflows";
        _values["Stage:Orleans:ConnectionString"] = "mongodb://silo.invalid";
        var refusal = Assert.Throws<PublishedModeRefused>(() => Options().EnsureComplete());
        Assert.DoesNotContain(_values["Stage:Orleans:ConnectionString"]!, refusal.Message);
    }
}
