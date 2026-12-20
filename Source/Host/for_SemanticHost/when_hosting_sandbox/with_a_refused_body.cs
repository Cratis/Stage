// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace Cratis.Stage.Host.for_SemanticHost.when_hosting_sandbox;

public class with_a_refused_body(ITestOutputHelper output) : for_SemanticHost.given.a_model_path
{
    [Theory]
    [InlineData("Billing.play", true)]
    [InlineData("Unmapped Billing.play", false)]
    async Task should_expose_only_a_validated_body_location(string display, bool mapped)
    {
        var path = Path.Combine(_directory, display);
        var model = for_SemanticRuntime.when_executing_command_validation_bodies.Model.Replace("context.Artifact.Amount <= 0", "MissingValue", StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, model);
        string[] arguments = ["--urls=http://127.0.0.1:0", $"--Stage:BodyWorker:CacheDirectory={Path.Combine(_directory, "cache")}", "--AllowedHosts=*"];
        var (app, _) = await SemanticHost.Build(arguments, path, hostMode: StageHostMode.Sandbox);
        await using var lifetime = app;
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        var response = await client.GetStringAsync("/stage/semantic/admission");
        output.WriteLine(response);
        using var document = JsonDocument.Parse(response);
        var entries = document.RootElement.GetProperty("entries").EnumerateArray();
        var command = Assert.Single(entries, entry => entry.GetProperty("kind").GetString() == "command");
        Assert.Contains("CS0103", command.GetProperty("details").GetString());
        Assert.Equal(mapped, command.TryGetProperty("location", out var location));
        if (mapped)
        {
            Assert.Equal(display, location.GetProperty("path").GetString());
            Assert.Equal(Array.FindIndex(model.Split('\n'), text => text.Contains("MissingValue", StringComparison.Ordinal)) + 1, location.GetProperty("line").GetInt32());
        }
        await app.StopAsync();
    }
}
