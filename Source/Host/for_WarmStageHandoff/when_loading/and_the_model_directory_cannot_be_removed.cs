// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Specifications;
using Xunit;

namespace Cratis.Stage.Host.for_WarmStageHandoff.when_loading;

public class and_the_model_directory_cannot_be_removed : given.a_warm_stage_handoff
{
    const UnixFileMode Writable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    string _parent = null!;
    string _modelDirectory = null!;
    WarmStageHandoff _handoffInReadOnlyParent = null!;
    StageHandoffResult _result;

    void Establish()
    {
        _parent = Path.Combine(_directory, "read-only");
        _modelDirectory = Path.Combine(_parent, "eventmodel");
        Directory.CreateDirectory(_modelDirectory);
        SetParentMode(UnixFileMode.UserRead | UnixFileMode.UserExecute);
        _handoffInReadOnlyParent = new WarmStageHandoff(_modelDirectory);
    }

    async Task Because()
    {
        try
        {
            _result = await _handoffInReadOnlyParent.Load(
                new StageLoadRequest(_handoffId, [new StageLoadFile("model.play", "application Test")]),
                Reset,
                CancellationToken.None);
        }
        finally
        {
            SetParentMode(Writable);
        }
    }

    void Destroy() => _handoffInReadOnlyParent.Dispose();

    [Fact] void should_accept_the_handoff() => _result.ShouldEqual(StageHandoffResult.Accepted);
    [Fact] void should_write_the_model() => File.Exists(Path.Combine(_modelDirectory, "model.play")).ShouldBeTrue();

    void SetParentMode(UnixFileMode mode)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_parent, mode);
        }
    }
}
