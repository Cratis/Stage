// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.Published.for_PublishedOptions;

public class when_the_grain_storage_setting_is_not_supported : a_published_configuration
{
    PublishedModeRefused _refusal = null!;

    void Establish() => _values["Stage:Orleans:Storage"] = "Redis";

    void Because() => _refusal = Assert.Throws<PublishedModeRefused>(() => Options().EnsureComplete());

    [Fact] void should_name_the_setting() => _refusal.Message.ShouldContain("Stage:Orleans:Storage");
    [Fact] void should_not_print_the_connection_string() => Assert.DoesNotContain(_values["Stage:Published:Storage:ConnectionString"]!, _refusal.Message);
}
