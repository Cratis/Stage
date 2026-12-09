// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle.Connections;
using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_WarmHost.when_loading_a_handoff;

public class and_the_kernel_is_not_identified_as_disposable : for_WarmStageHandoff.given.a_warm_stage_handoff
{
    [Theory]
    [InlineData(null)]
    [InlineData("chronicle://shared.example:35000")]
    [InlineData("chronicle://localhost:35000,shared.example:35000")]
    async Task should_refuse_without_changing_the_model_resetting_or_restarting(string? connection)
    {
        var existingFile = Path.Combine(_directory, "existing.play");
        await File.WriteAllTextAsync(existingFile, "application Existing");
        var restarted = false;

        var result = await WarmHost.Load(
            _handoff,
            new StageLoadRequest(_handoffId, [new StageLoadFile("model.play", "application Test")]),
            (connection is null ? null : new ChronicleConnectionString(connection), Reset),
            () => restarted = true,
            CancellationToken.None);

        ((IStatusCodeHttpResult)result).StatusCode.ShouldEqual(StatusCodes.Status409Conflict);
        File.Exists(Path.Combine(_directory, "model.play")).ShouldBeFalse();
        (await File.ReadAllTextAsync(existingFile)).ShouldEqual("application Existing");
        _resetCount.ShouldEqual(0);
        restarted.ShouldBeFalse();
    }
}
