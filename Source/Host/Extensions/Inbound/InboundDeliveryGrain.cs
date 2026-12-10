// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography;
using Microsoft.Extensions.Options;

namespace Cratis.Stage.Host.Extensions.Inbound;

/// <summary>
/// The grain of one stored inbound request.
/// </summary>
/// <param name="state">The persisted state.</param>
/// <param name="options">The <see cref="ExtensionOptions"/>.</param>
/// <param name="time">The clock.</param>
public sealed class InboundDeliveryGrain(
    [PersistentState("inbound-delivery", WellKnownGrainStorageProviders.Workflows)] IPersistentState<InboundDeliveryState> state,
    IOptions<ExtensionOptions> options,
    TimeProvider time) : Grain, IInboundDeliveryGrain
{
    // The same grain turn owns the delivery decision and the index update, so cleanup cannot close a newer delivery.
    IInboundIndexGrain Index => GrainFactory.GetGrain<IInboundIndexGrain>(IInboundIndexGrain.Key);

    /// <inheritdoc/>
    public async Task<InboundReceipt> Receive(InboundDelivery proposed, TimeSpan window)
    {
        var receipt = state.State.Delivery is { } existing && InboundDeliveryRules.IsReplay(existing, time.GetUtcNow(), window)
            ? new InboundReceipt(existing with { Replays = existing.Replays + 1 }, true)
            : new InboundReceipt(proposed with { Status = InboundStatus.Pending, NextAttempt = proposed.Received }, false);

        await Store(receipt.Delivery);

        // Redelivery repairs admission if the last receive persisted the delivery but could not index it.
        if (receipt.Delivery.IsOpen) await Index.Open(this.GetPrimaryKeyString());
        return receipt;
    }

    /// <inheritdoc/>
    public Task<InboundDelivery?> Get() => Task.FromResult(state.State.Delivery);

    /// <inheritdoc/>
    public async Task<InboundDelivery?> GetOpen()
    {
        if (state.State.Delivery is { IsOpen: true } open) return open;

        await Index.Close(this.GetPrimaryKeyString());
        return null;
    }

    /// <inheritdoc/>
    public async Task<InboundDelivery> Settle(InboundOutcome outcome, int responseStatus, string reason)
    {
        var settled = state.State.Delivery ?? throw new InvalidOperationException($"The inbound request {this.GetPrimaryKeyString()} was never stored.");
        if (settled.IsOpen)
        {
            settled = InboundDeliveryRules.Settle(settled, outcome, responseStatus, reason, time.GetUtcNow(), options.Value.Inbound);
            await Store(settled);
        }

        if (!settled.IsOpen) await Index.Close(this.GetPrimaryKeyString());
        return settled;
    }

    /// <inheritdoc/>
    public async Task<InboundDelivery?> Requeue()
    {
        if (state.State.Delivery is not { } current || current.Status is not (InboundStatus.Failed or InboundStatus.Rejected)) return null;

        var requeued = current with { Status = InboundStatus.Pending, Attempts = 0, NextAttempt = time.GetUtcNow(), Completed = null, Reason = "Retried by an operator." };

        // If interrupted, a closed delivery remains retryable and the dispatcher can prune its unused entry.
        await Index.Open(this.GetPrimaryKeyString());
        await Store(requeued);
        return requeued;
    }

    async Task Store(InboundDelivery delivery)
    {
        state.State.Delivery = delivery;
        try
        {
            await state.WriteStateAsync();
        }
        catch
        {
            DeactivateOnIdle();
            throw;
        }
    }
}

/// <summary>
/// The persisted state of an <see cref="InboundDeliveryGrain"/>.
/// </summary>
[GenerateSerializer]
[Alias("Cratis.Stage.Host.Extensions.Inbound.InboundDeliveryState")]
public sealed class InboundDeliveryState
{
    /// <summary>
    /// Gets or sets the delivery.
    /// </summary>
    [Id(0)]
    public InboundDelivery? Delivery { get; set; }
}
