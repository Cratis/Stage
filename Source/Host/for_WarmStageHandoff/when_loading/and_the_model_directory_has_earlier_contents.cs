// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_WarmStageHandoff.when_loading;

public class and_the_model_directory_has_earlier_contents : given.a_warm_stage_handoff
{
    StageHandoffResult _result;

    void Establish()
    {
        File.WriteAllText(Path.Combine(_directory, "earlier.play"), "earlier");
        File.WriteAllText(Path.Combine(_directory, ".hidden"), "earlier");
        Directory.CreateDirectory(Path.Combine(_directory, "nested", "deeper"));
        File.WriteAllText(Path.Combine(_directory, "nested", "deeper", "earlier.play"), "earlier");
    }

    async Task Because() => _result = await _handoff.Load(
        new StageLoadRequest(_handoffId, [new StageLoadFile("model.play", "application Test")]),
        Reset,
        CancellationToken.None);

    [Fact] void should_accept_the_handoff() => _result.ShouldEqual(StageHandoffResult.Accepted);
    [Fact] void should_only_leave_the_handed_model() => Directory.GetFileSystemEntries(_directory).Select(Path.GetFileName).Order(StringComparer.Ordinal).ShouldContainOnly([WarmStageHandoff.HandoffFileName, "model.play"]);
}
