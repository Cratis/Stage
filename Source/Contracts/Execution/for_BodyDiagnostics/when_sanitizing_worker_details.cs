// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Contracts.Execution.for_BodyDiagnostics;

public class when_sanitizing_worker_details : Specification
{
    [Theory]
    [InlineData(@"\\server\share\private model\source.play")]
    [InlineData(@"C:\private model\source.play")]
    [InlineData("/private model/source.play")]
    void should_not_disclose_any_part_of_an_absolute_path(string path) =>
        Assert.Equal("CODE: Failed [path]", BodyDiagnostics.Format("CODE", $"Failed {path}"));

    [Fact]
    void should_round_trip_only_a_known_worker_location()
    {
        const string path = "model/Billing.play";
        var message = BodyDiagnostics.Format("CODE", "compiler error", (path, 17));
        var entry = new BodyUnitEntry("body", "CommandValidation", false, "CODE", message);
        Assert.Equal((path, 17), BodyDiagnostics.ReadLocation(entry, new HashSet<string> { path }));
        Assert.Null(BodyDiagnostics.ReadLocation(entry, new HashSet<string>()));
        Assert.Null(BodyDiagnostics.ReadLocation(entry with { DiagnosticMessage = BodyDiagnostics.Format("CODE", "compiler error") }, new HashSet<string> { path }));
    }

    [Fact]
    void should_strip_paths_stack_frames_and_multiline_details()
    {
        var text = BodyDiagnostics.Format(BodyDiagnostics.WorkerFailed, "Failed /private/model/body.cs\r\n at Worker.Execute()");
        text.ShouldNotContain("/private");
        text.ShouldNotContain("Worker.Execute");
        text.ShouldNotContain("\n");
        BodyDiagnostics.Format(BodyDiagnostics.WorkerFailed, new string('x', 500)).Length.ShouldEqual(240);
    }
}
