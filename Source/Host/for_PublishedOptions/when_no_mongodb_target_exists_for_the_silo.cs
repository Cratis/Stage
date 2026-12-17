// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.Published.for_PublishedOptions;

[PerFactSpecificationLifecycle]
public class when_no_mongodb_target_exists_for_the_silo : a_published_configuration
{
    const string ExternalConnection = "chronicle://kernel.invalid";
    string? _file;

    void Establish() => _values["Stage:Published:Storage:Type"] = "PostgreSql";

    static string MissingFile() => Path.Combine(Path.GetTempPath(), $"stage-missing-{Guid.NewGuid():N}", "connection-string");

    void Destroy()
    {
        if (_file is not null)
        {
            File.Delete(_file);
        }
    }

    [Fact]
    void should_start_with_grains_in_memory()
    {
        var options = Options();
        options.Problems().ShouldBeEmpty();
        Assert.Null(options.GrainStorageFor("app-shop"));
        options.FallsBackToInMemoryGrains.ShouldBeTrue();
    }

    [Fact]
    void should_also_start_with_grains_in_memory_with_only_an_external_kernel()
    {
        _file = Path.GetTempFileName();
        File.WriteAllText(_file, ExternalConnection);
        _environment[SandboxRuntimeConventions.ConnectionStringFile] = _file;
        _values.Remove("Stage:Published:Storage:ConnectionString");
        _values.Remove("Stage:Published:Storage:Type");
        var options = Options();
        options.Problems().ShouldBeEmpty();
        Assert.Null(options.GrainStorageFor("app-shop"));
        options.FallsBackToInMemoryGrains.ShouldBeTrue();
    }

    [Fact]
    void should_not_fall_back_when_memory_is_chosen_explicitly()
    {
        _values["Stage:Orleans:Storage"] = "InMemory";
        Options().FallsBackToInMemoryGrains.ShouldBeFalse();
    }

    [Fact]
    void should_not_fall_back_when_the_published_storage_is_mongodb()
    {
        _values.Remove("Stage:Published:Storage:Type");
        Options().FallsBackToInMemoryGrains.ShouldBeFalse();
    }

    [Fact]
    void should_refuse_to_start_when_mongodb_is_chosen_explicitly()
    {
        _values["Stage:Orleans:Storage"] = "MongoDB";
        var refusal = Assert.Throws<PublishedModeRefused>(() => Options().EnsureComplete());
        refusal.Message.ShouldContain("Stage:Orleans:ConnectionString");
        refusal.Message.ShouldContain("Stage:Orleans:Storage=InMemory");
        Assert.DoesNotContain(_values["Stage:Published:Storage:ConnectionString"]!, refusal.Message);
    }

    [Fact]
    void should_refuse_to_start_when_the_silo_connection_string_file_is_missing()
    {
        _values["Stage:Orleans:ConnectionStringFile"] = MissingFile();
        var options = Options();
        options.FallsBackToInMemoryGrains.ShouldBeFalse();
        Assert.Throws<PublishedModeRefused>(options.EnsureComplete).Message.ShouldContain("Stage:Orleans:ConnectionString");
        Assert.Throws<PublishedModeRefused>(() => options.GrainStorageFor("app-shop"));
    }

    [Fact]
    void should_refuse_to_start_when_the_mongodb_storage_connection_string_file_is_missing()
    {
        _file = Path.GetTempFileName();
        File.WriteAllText(_file, ExternalConnection);
        _environment[SandboxRuntimeConventions.ConnectionStringFile] = _file;
        _values.Remove("Stage:Published:Storage:Type");
        _values.Remove("Stage:Published:Storage:ConnectionString");
        _values["Stage:Published:Storage:ConnectionStringFile"] = MissingFile();
        var options = Options();
        options.FallsBackToInMemoryGrains.ShouldBeFalse();
        Assert.Throws<PublishedModeRefused>(options.EnsureComplete).Message.ShouldContain("Stage:Orleans:ConnectionString");
    }

    [Fact]
    void should_refuse_to_resolve_grain_storage_when_mongodb_is_chosen_explicitly()
    {
        _values["Stage:Orleans:Storage"] = "MongoDB";
        Assert.Throws<PublishedModeRefused>(() => Options().GrainStorageFor("app-shop"));
    }
}
