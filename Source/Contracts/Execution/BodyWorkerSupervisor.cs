// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Screenplay.Semantics;

namespace Cratis.Stage.Contracts.Execution;

/// <summary>Supervises a short-lived compiler and a serialized execute pipe. Never loads body assemblies.</summary>
/// <param name="options">The process bounds and launch settings.</param>
public sealed class BodyWorkerSupervisor(BodyWorkerOptions options) : IBodyWorkerClient, IAsyncDisposable
{
    readonly SemaphoreSlim _gate = new(1, 1);
    readonly CancellationTokenSource _lifetime = new();
    readonly Lock _disposeLock = new();
    Task? _disposeTask;
    BodyWorkerProcess? _worker;
    BodyUnitManifest? _manifest;

    /// <summary>Creates an execute supervisor over an already compiled immutable manifest.</summary>
    /// <param name="options">The process bounds and launch settings.</param>
    /// <param name="manifest">The compiled manifest reused by this run.</param>
    public BodyWorkerSupervisor(BodyWorkerOptions options, BodyUnitManifest manifest) : this(options) => _manifest = manifest;

    /// <summary>Gets the persistent execute child's identity, or null after a kill.</summary>
    public int? ProcessId => _worker?.ProcessId;

    /// <inheritdoc/>
    public Task<BodyUnitManifest> CompileAsync(string modelPath, CancellationToken cancellationToken = default) => CompileAsync(modelPath, null, null, cancellationToken);

    /// <summary>Compiles using the same catalog and application identity as the caller's loaded model.</summary>
    /// <param name="modelPath">The source model path.</param>
    /// <param name="catalogPath">The optional catalog path.</param>
    /// <param name="applicationName">The optional application identity name.</param>
    /// <param name="cancellationToken">The caller cancellation.</param>
    /// <returns>The immutable compilation manifest.</returns>
    public Task<BodyUnitManifest> CompileAsync(string modelPath, string? catalogPath, string? applicationName, CancellationToken cancellationToken = default) => CompileAsync(modelPath, catalogPath, applicationName, null, cancellationToken);

    /// <summary>Compiles for the target framework of the given scaffold profile version.</summary>
    /// <param name="modelPath">The source model path.</param>
    /// <param name="catalogPath">The optional catalog path.</param>
    /// <param name="applicationName">The optional application identity name.</param>
    /// <param name="profileVersion">The scaffold profile version, or null for the default version 3.</param>
    /// <param name="cancellationToken">The caller cancellation.</param>
    /// <returns>The immutable compilation manifest.</returns>
    public async Task<BodyUnitManifest> CompileAsync(string modelPath, string? catalogPath, string? applicationName, string? profileVersion, CancellationToken cancellationToken = default)
    {
        var request = new BodyWorkerRequest(Guid.NewGuid().ToString("N"), "compile")
        {
            ModelPath = Path.GetFullPath(modelPath),
            CatalogPath = catalogPath is null ? null : Path.GetFullPath(catalogPath),
            ApplicationName = applicationName,
            ProfileVersion = profileVersion,
            AllowRefusedSpecifications = options.AllowRefusedSpecifications,
            CacheDirectory = Path.GetFullPath(options.CacheDirectory)
        };
        var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        _manifest = response.Manifest ?? new(string.Empty, [new("*", string.Empty, false, BodyDiagnostics.WorkerFailed, response.Evaluation?.Diagnostic)]);
        return _manifest;
    }

    /// <inheritdoc/>
    public Task<BodyEvaluation> EvaluateAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default) => InvokeAsync("evaluate", request, cancellationToken);

    /// <inheritdoc/>
    public Task<BodyEvaluation> ValidateAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default) => InvokeAsync("validate", request, cancellationToken);

    /// <inheritdoc/>
    public Task<BodyEvaluation> ReduceAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default) => InvokeAsync("reduce", request, cancellationToken);

    /// <inheritdoc/>
    public Task<BodyEvaluation> HandleAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default) => InvokeAsync("handle", request, cancellationToken);

    /// <inheritdoc/>
    public Task<BodyEvaluation> ComputeAsync(BodyEvaluationRequest request, CancellationToken cancellationToken = default) =>
        InvokeAsync("compute", request, cancellationToken);

    /// <summary>Issues one correlated request. Only a subsequent call can restart a failed execute worker.</summary>
    /// <param name="request">The correlated worker request.</param>
    /// <param name="cancellationToken">The caller cancellation.</param>
    /// <returns>The worker response or an explicit failure.</returns>
    public async Task<BodyWorkerResponse> SendAsync(BodyWorkerRequest request, CancellationToken cancellationToken = default)
    {
        using var linked = Link(cancellationToken);
        if (linked is null) return Failure(request.Id, BodyDiagnostics.WorkerFailed, "Body worker is disposed.");
        await _gate.WaitAsync(linked.Token).ConfigureAwait(false);
        BodyWorkerProcess? active = null;
        var phase = "startup";
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            active = Worker(request.Kind);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(linked.Token);
            deadline.CancelAfter(request.Kind == "compile" ? options.CompileTimeoutMs : options.TimeoutMs);
            await active.StartAsync(deadline.Token).ConfigureAwait(false);
            phase = "exchange";
            var response = await active.ExchangeAsync(request, deadline.Token).ConfigureAwait(false);
            phase = "response validation";
            return ValidateResponse(request, response);
        }
        catch (OperationCanceledException)
        {
            await KillAsync(active).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return linked.IsCancellationRequested
                ? Failure(request.Id, BodyDiagnostics.WorkerFailed, "Body worker is shutting down.")
                : Failure(request.Id, BodyDiagnostics.ExceededTime, "Body worker exceeded its wall-time limit.");
        }
        catch (Exception exception) when (exception is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            await KillAsync(active).ConfigureAwait(false);
            return WorkerFailure(request.Id, active, exception, phase);
        }
        finally
        {
            if (request.Kind == "compile" && active is not null) await active.DisposeAsync().ConfigureAwait(false);
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        lock (_disposeLock) return new(_disposeTask ??= DisposeCoreAsync());
    }

    static BodyWorkerResponse Failure(string id, string code, string message) => new(id)
    {
        Evaluation = new(code switch { BodyDiagnostics.ExceededTime => "exceeded-time", BodyDiagnostics.ExceededMemory => "exceeded-memory", _ => "faulted" }, Diagnostic: BodyDiagnostics.Format(code, message))
    };

    static bool ValidationOutcome(BodyEvaluation validation) => validation.Outcome switch
    {
        "satisfied" => validation.Messages.IsDefaultOrEmpty,
        "unsatisfied" => BodyValidationBounds.Valid(validation.Messages),
        _ => FailureOutcome(validation.Outcome)
    };

    static bool ReductionOutcome(BodyEvaluation reduction) => reduction.Outcome switch
    {
        "state" => reduction.Value is not null,
        "delete" => true,
        _ => FailureOutcome(reduction.Outcome)
    };

    static bool HandlerOutcome(BodyEvaluation handler, ImmutableArray<BodyProducedEvent> expected) => handler.Messages.IsDefaultOrEmpty && (handler.Outcome == "produced"
        ? handler.Value is { } value && IsCompositeArray(value, expected)
        : handler.Value is null && FailureOutcome(handler.Outcome));

    // Produced payloads must decode completely, even when an older manifest lacks the shape metadata.
    static bool IsCompositeArray(JsonElement wire, ImmutableArray<BodyProducedEvent> expected)
    {
        try
        {
            return SemanticValueWire.Read(wire) is SemanticArrayValue array &&
                (expected.IsDefaultOrEmpty ? array.Values.All(item => item is SemanticCompositeValue) : MatchesShape(array, expected));
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    static bool MatchesShape(SemanticArrayValue array, ImmutableArray<BodyProducedEvent> expected) =>
        array.Values.Length == expected.Length && array.Values.Zip(expected).All(pair =>
            pair.First is SemanticCompositeValue composite && pair.Second is { PropertyIds.IsDefault: false } schema &&
            composite.Properties.Length == schema.PropertyIds.Length &&
            composite.Properties.Select(property => property.TargetProperty.ToString()).ToHashSet(StringComparer.Ordinal).SetEquals(schema.PropertyIds));

    static bool FailureOutcome(string outcome) =>
        outcome == "refused" || outcome == "faulted" || outcome == "exceeded-time" || outcome == "exceeded-memory";

    static BodyWorkerResponse WorkerFailure(string id, BodyWorkerProcess? process, Exception exception, string phase) => process?.ExceededMemory == true
        ? Failure(id, BodyDiagnostics.ExceededMemory, "Body worker exhausted its memory limit.")
        : Failure(id, BodyDiagnostics.WorkerFailed, $"Body worker failed or returned an invalid response. Exception: {exception.GetType().Name}; phase: {phase}.");

    BodyWorkerResponse ValidateResponse(BodyWorkerRequest request, BodyWorkerResponse response)
    {
        if (!ValidResponse(request, response)) throw new IOException("Worker response did not match the request.");
        return response;
    }

    bool ValidResponse(BodyWorkerRequest request, BodyWorkerResponse response) => response.Id == request.Id && request.Kind switch
    {
        "compile" => response.Manifest is not null || response.Evaluation is not null,
        "shutdown" => true,
        _ => response.Evaluation is { } evaluation && ValidEvaluation(request, evaluation)
    };

    // A handle reply is checked against the unit dispatched with the request, not a manifest a later compilation may have replaced.
    bool ValidEvaluation(BodyWorkerRequest request, BodyEvaluation evaluation) => request.Kind switch
    {
        "evaluate" => new[] { "satisfied", "unsatisfied", "refused", "faulted", "exceeded-time", "exceeded-memory" }.Contains(evaluation.Outcome, StringComparer.Ordinal),
        "validate" => ValidationOutcome(evaluation),
        "reduce" => ReductionOutcome(evaluation),
        "compute" => BodyComputeWire.Valid(evaluation, request.Unit?.Compute),
        "handle" => HandlerOutcome(evaluation, (request.Unit ?? CompiledUnit(request.Evaluation?.RequirementId))?.ProducedEvents ?? []),
        _ => false
    };

    async Task<BodyEvaluation> InvokeAsync(string kind, BodyEvaluationRequest request, CancellationToken cancellationToken)
    {
        var unit = CompiledUnit(request.RequirementId);
        if (unit is null) return Failure(string.Empty, BodyDiagnostics.WorkerFailed, "No compiled unit exists for this requirement.").Evaluation!;
        if (!unit.Admitted) return new("refused", Diagnostic: unit.DiagnosticMessage);
        var response = await SendAsync(new(Guid.NewGuid().ToString("N"), kind) { Unit = unit, Evaluation = request, CacheDirectory = Path.GetFullPath(options.CacheDirectory) }, cancellationToken).ConfigureAwait(false);
        return response.Evaluation!;
    }

    BodyUnitEntry? CompiledUnit(string? requirementId) => _manifest?.Entries.FirstOrDefault(entry => entry.RequirementId == requirementId);

    BodyWorkerProcess Worker(string kind) => kind == "compile" ? new(options, "compile") : _worker ??= new(options, "execute");

    CancellationTokenSource? Link(CancellationToken caller)
    {
        lock (_disposeLock) return _disposeTask is null ? CancellationTokenSource.CreateLinkedTokenSource(caller, _lifetime.Token) : null;
    }

    async Task DisposeCoreAsync()
    {
        await _lifetime.CancelAsync().ConfigureAwait(false);
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await KillAsync(_worker).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
            _lifetime.Dispose();
        }
    }

    async Task KillAsync(BodyWorkerProcess? process)
    {
        if (process is null) return;
        await process.DisposeAsync().ConfigureAwait(false);
        if (ReferenceEquals(process, _worker)) _worker = null;
    }
}
