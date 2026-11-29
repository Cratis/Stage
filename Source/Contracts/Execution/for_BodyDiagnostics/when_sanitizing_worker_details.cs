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

    [Theory]
    [InlineData("", "/private/source.cs")]
    [InlineData("file=", @"C:\private model\source.cs")]
    [InlineData("in (", @"\\server\private\source.cs")]
    [InlineData("file \"", "/private/source.cs")]
    void should_mask_absolute_paths_at_a_boundary(string boundary, string path) =>
        Assert.Equal($"CODE: {boundary}[path]", BodyDiagnostics.Format("CODE", boundary + path));

    [Fact]
    void should_keep_the_relative_attachment_and_its_compiler_diagnostic()
    {
        const string diagnostic = "Validations/Reason.cs(3,5): error CS0103: Unknown name";
        Assert.Equal($"CODE: {diagnostic}", BodyDiagnostics.Format("CODE", diagnostic));
    }

    [Theory]
    [InlineData(225)]
    [InlineData(226)]
    [InlineData(227)]
    void should_keep_the_location_whole_or_omit_it_when_the_codes_cannot_fit(int length)
    {
        var location = new string('a', length);
        var result = BodyDiagnostics.Format("CODE", new BodyCompilerDiagnostic(null, location, "CS0103", "compiler message"));
        var expected = length <= 226 ? $"CODE: {location}: CS0103" : "CODE: CS0103: compiler message";
        Assert.Equal(expected, result);
    }

    [Fact]
    void should_round_trip_only_a_known_worker_location()
    {
        const string path = "model/Billing.play";
        var message = BodyDiagnostics.Format("CODE", new BodyCompilerDiagnostic((path, 17), "Validation body Rules=/Reason.cs:1:8", "CS0103", "Failed /private/model.cs"));
        Assert.Equal("CODE: model/Billing.play:17: Validation body Rules=/Reason.cs:1:8: CS0103: Failed [path]", message);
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
