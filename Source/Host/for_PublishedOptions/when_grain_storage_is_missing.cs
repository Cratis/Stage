// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.Published.for_PublishedOptions;

[PerFactSpecificationLifecycle]
public class when_grain_storage_is_missing : a_published_configuration
{
    const string ExternalConnection = "chronicle://kernel.invalid";
    PublishedModeRefused _refusal = null!;

    void Establish() => _values["Stage:Published:Storage:Type"] = "PostgreSql";

    void Because() => _refusal = Assert.Throws<PublishedModeRefused>(() => Options().EnsureComplete());

    [Fact] void should_refuse_to_start() => _refusal.Problems.Count.ShouldEqual(1);
    [Fact] void should_name_the_setting() => _refusal.Message.ShouldContain("Stage:Orleans:ConnectionString");
    [Fact] void should_name_the_mounted_secret_setting() => _refusal.Message.ShouldContain("Stage:Orleans:ConnectionStringFile");
    [Fact] void should_offer_the_in_memory_opt_out() => _refusal.Message.ShouldContain("Stage:Orleans:Storage=InMemory");
    [Fact] void should_not_print_the_connection_string() => Assert.DoesNotContain(_values["Stage:Published:Storage:ConnectionString"]!, _refusal.Message);

    [Fact]
    void should_also_refuse_to_start_with_only_an_external_kernel()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, ExternalConnection);
            _environment[SandboxRuntimeConventions.ConnectionStringFile] = file;
            _values.Remove("Stage:Published:Storage:ConnectionString");
            _values.Remove("Stage:Published:Storage:Type");
            var refusal = Assert.Throws<PublishedModeRefused>(() => Options().EnsureComplete());
            refusal.Message.ShouldContain("Stage:Orleans:ConnectionString");
            Assert.DoesNotContain(ExternalConnection, refusal.Message);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
