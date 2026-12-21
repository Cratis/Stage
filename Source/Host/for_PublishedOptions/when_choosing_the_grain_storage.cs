// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.Published.for_PublishedOptions;

[PerFactSpecificationLifecycle]
public class when_choosing_the_grain_storage : a_published_configuration
{
    string? _file;

    void Destroy()
    {
        if (_file is not null)
        {
            File.Delete(_file);
        }
    }

    [Fact]
    void should_use_the_storage_connection_for_mongodb() =>
        Options().GrainStorageFor("app-shop")!.ConnectionString.ShouldEqual(_values["Stage:Published:Storage:ConnectionString"]);

    [Fact]
    void should_name_the_database_after_the_event_store() =>
        Options().GrainStorageFor("app-shop")!.DatabaseName.ShouldEqual("app-shop+silo");

    [Fact]
    void should_use_the_configured_connection_instead()
    {
        _values["Stage:Orleans:ConnectionString"] = "mongodb://silo.invalid";
        Options().GrainStorageFor("app-shop")!.ConnectionString.ShouldEqual(_values["Stage:Orleans:ConnectionString"]);
    }

    [Fact]
    void should_read_the_connection_from_a_mounted_secret()
    {
        const string Connection = "mongodb://mounted-silo.invalid";
        _file = Path.GetTempFileName();
        File.WriteAllText(_file, $"{Connection}\n");
        _values["Stage:Orleans:ConnectionStringFile"] = _file;
        Options().GrainStorageFor("app-shop")!.ConnectionString.ShouldEqual(Connection);
    }

    [Fact]
    void should_use_the_configured_database_name()
    {
        _values["Stage:Orleans:DatabaseName"] = " shop-workflows ";
        Options().GrainStorageFor("app-shop")!.DatabaseName.ShouldEqual("shop-workflows");
    }

    [Fact]
    void should_keep_grains_in_memory_when_explicitly_configured()
    {
        _values["Stage:Published:Storage:Type"] = "PostgreSql";
        _values["Stage:Orleans:Storage"] = "inmemory";
        var options = Options();
        Assert.Null(options.GrainStorageFor("app-shop"));
        options.Problems().ShouldBeEmpty();
    }

    [Fact]
    void should_not_print_connection_strings_in_diagnostics()
    {
        _values["Stage:Orleans:ConnectionString"] = "mongodb://silo.invalid";
        var options = Options();
        Assert.DoesNotContain(_values["Stage:Orleans:ConnectionString"]!, options.ToString());
        Assert.DoesNotContain(_values["Stage:Published:Storage:ConnectionString"]!, options.ToString());
        Assert.DoesNotContain(_values["Stage:Orleans:ConnectionString"]!, options.GrainStorageFor("app-shop")!.ToString());
    }
}
