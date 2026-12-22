// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Stage.Contracts.Semantics;

namespace Cratis.Stage.Host;

public enum StageHandoffResult
{
    Accepted,
    Conflict,
    InvalidPath
}

public sealed record StageLoadFile(string Path, string Content);

public sealed record StageLoadRequest(Guid HandoffId, IReadOnlyList<StageLoadFile> Files);

public sealed record StageUnsupportedIssue(string Capability, string Artifact, string Details);

/// <summary>
/// Describes an artifact refused without blocking the rest of the model.
/// </summary>
/// <param name="Kind">The kind of artifact refused.</param>
/// <param name="Artifact">The artifact identifier reported by admission.</param>
/// <param name="Capability">The capability that was refused.</param>
/// <param name="Details">The reason this artifact is not executed.</param>
public sealed record StageRefusal(string Kind, string Artifact, string Capability, string Details)
{
    /// <summary>
    /// Gets the artifact's model name, when available.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }
}

public sealed record StageStatus(string State, StageStatusModel? Model, Guid? HandoffId)
{
    /// <summary>
    /// Gets the selected runtime engine: <c language="text">eventmodel</c> or <c language="text">semantic</c>.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Engine { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<StageUnsupportedIssue>? Issues { get; init; }

    /// <summary>
    /// Gets non-blocking refusals: artifacts the running model does not execute while the rest runs.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<StageRefusal>? Refusals { get; init; }

    /// <summary>
    /// Gets non-blocking semantic compiler diagnostics with their original severity and location.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SemanticModelLoadDiagnostic>? Notes { get; init; }
}

public sealed record StageStatusModel(string Name);

public sealed class WarmStageHandoff(string modelDirectory) : IDisposable
{
    public const string HandoffFileName = ".stage-handoff-id";

    readonly SemaphoreSlim _lock = new(1, 1);
    bool _accepted;

    public static Guid? ReadHandoffId(string directory)
    {
        var path = Path.Combine(directory, HandoffFileName);
        return File.Exists(path) && Guid.TryParse(File.ReadAllText(path), out var handoffId) ? handoffId : null;
    }

    public StageStatus GetStatus() => new(_accepted ? "loading" : "warm", null, _accepted ? ReadHandoffId() : null)
    {
        Engine = "semantic"
    };

    public async Task<StageHandoffResult> Load(
        StageLoadRequest request,
        Func<CancellationToken, Task> resetKernel,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_accepted)
            {
                return StageHandoffResult.Conflict;
            }

            var files = ResolveFiles(request.Files);
            if (files is null)
            {
                return StageHandoffResult.InvalidPath;
            }

            _accepted = true;
            try
            {
                ClearModelDirectory();
                foreach (var (path, content) in files)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await File.WriteAllTextAsync(path, content, cancellationToken);
                }
                await File.WriteAllTextAsync(Path.Combine(modelDirectory, HandoffFileName), request.HandoffId.ToString(), cancellationToken);
                await resetKernel(cancellationToken);

                return StageHandoffResult.Accepted;
            }
            catch
            {
                _accepted = false;
                throw;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();

    Guid? ReadHandoffId() => ReadHandoffId(modelDirectory);

    List<(string Path, string Content)>? ResolveFiles(IReadOnlyList<StageLoadFile> files)
    {
        var directory = Path.GetFullPath(modelDirectory);
        var prefix = directory.EndsWith(Path.DirectorySeparatorChar) ? directory : $"{directory}{Path.DirectorySeparatorChar}";
        var resolved = new List<(string Path, string Content)>(files.Count);

        foreach (var file in files)
        {
            var relativePath = file.Path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            var path = Path.GetFullPath(Path.Combine(directory, relativePath));
            if (Path.IsPathRooted(file.Path) || !path.StartsWith(prefix, StringComparison.Ordinal))
            {
                return null;
            }
            resolved.Add((path, file.Content));
        }

        return resolved;
    }

    void ClearModelDirectory()
    {
        // The directory itself stays: a non-root user cannot remove it from the container root, and a mount point cannot be removed.
        var directory = Directory.CreateDirectory(modelDirectory);
        foreach (var file in directory.EnumerateFiles())
        {
            file.Delete();
        }

        foreach (var subdirectory in directory.EnumerateDirectories())
        {
            subdirectory.Delete(true);
        }
    }
}
