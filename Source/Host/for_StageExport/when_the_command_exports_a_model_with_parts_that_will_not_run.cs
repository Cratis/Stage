// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.Export.for_StageExport;

public class when_the_command_exports_a_model_with_parts_that_will_not_run : given.an_exportable_model
{
    const string WithQuery = """
        concept Name : String
          validate csharp
            ```csharp
            yield break;
            ```
        module Work
          feature Items
            slice StateView View
              readmodel Snapshot
                id Name key
              query SnapshotById => Snapshot?
                by id Name
        """;

    const string WithReaction = """
        trigger BatchRequested
          batchId String
        module Work
          feature Processing
            slice StateChange Register
              command RegisterBatch
                batchId String identifier
                produces BatchRegistered
                  for batchId
                  batchId = batchId
              event BatchRegistered
                batchId String
            slice Automation Batches
              command FinishBatch
                batchId String identifier
                produces BatchFinished
                  for batchId
                  batchId = batchId
              event BatchFinished
                batchId String
              reaction ProcessBatch
                when BatchRequested
                  batchId
                  invokes FinishBatch
                    batchId = batchId
        """;

    (int ExitCode, string Output, string Error) _plain;
    (int ExitCode, string Output, string Error) _query;
    (int ExitCode, string Output, string Error) _reaction;

    async Task Because()
    {
        _plain = await Export("plain");
        await File.WriteAllTextAsync(Path.Combine(_model, "work.play"), WithQuery);
        _query = await Export("query");
        await File.WriteAllTextAsync(Path.Combine(_model, "work.play"), WithReaction);
        _reaction = await Export("reaction");
    }

    async Task<(int ExitCode, string Output, string Error)> Export(string folder)
    {
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        var exitCode = await StageExportCommand.Run(["--model", _model, "--version", "1.2.0", "--name", "my-shop", "--output", Output(folder)], output, error);

        return (exitCode, output.ToString(), error.ToString());
    }

    [Fact] void should_succeed() => new[] { _plain.ExitCode, _query.ExitCode, _reaction.ExitCode }.All(exitCode => exitCode == 0).ShouldBeTrue();
    [Fact] void should_write_nothing_to_the_error_output_when_everything_runs() => _plain.Error.ShouldEqual(string.Empty);
    [Fact] void should_only_write_the_folder_to_the_output() => _query.Output.ShouldEqual($"Exported my-shop 1.2.0 to {Output("query")}{Environment.NewLine}");
    [Fact] void should_list_the_query_with_its_reason() => _query.Error.ShouldContain("query 'SnapshotById': Code validations on query arguments");
    [Fact] void should_list_the_reaction() => _reaction.Error.ShouldContain("reaction 'ProcessBatch': ");
    [Fact] void should_say_why_the_reaction_does_not_run() => _reaction.Error.ShouldContain("Not executed at runtime");
}
