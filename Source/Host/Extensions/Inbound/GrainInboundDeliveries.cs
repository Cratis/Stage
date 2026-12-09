// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Host.Extensions.Inbound;

/// <summary>
/// Keeps inbound requests in grains, so they survive a restart and a request acknowledged is never lost.
/// </summary>
/// <param name="grains">The <see cref="IGrainFactory"/>.</param>
/// <param name="options">The <see cref="ExtensionOptions"/>.</param>
public sealed class GrainInboundDeliveries(IGrainFactory grains, Microsoft.Extensions.Options.IOptions<ExtensionOptions> options) : IInboundDeliveries
{
    IInboundIndexGrain Index => grains.GetGrain<IInboundIndexGrain>(IInboundIndexGrain.Key);

    /// <inheritdoc/>
    public Task<InboundReceipt> Receive(InboundDelivery delivery) => grains.GetGrain<IInboundDeliveryGrain>(delivery.Id).Receive(delivery, options.Value.Inbound.ReplayWindow);

    /// <inheritdoc/>
    public async Task<int> CountOpen() => (await Index.ListOpen()).Count;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<InboundDelivery>> Due(DateTimeOffset now)
    {
        var open = new List<InboundDelivery>();
        foreach (var id in await Index.ListOpen())
        {
            if (await grains.GetGrain<IInboundDeliveryGrain>(id).GetOpen() is { } delivery) open.Add(delivery);
        }

        return [.. open.Where(delivery => delivery.NextAttempt <= now).OrderBy(delivery => delivery.Received)];
    }

    /// <inheritdoc/>
    public Task<InboundDelivery> Settle(string id, InboundOutcome outcome, int responseStatus, string reason) => grains.GetGrain<IInboundDeliveryGrain>(id).Settle(outcome, responseStatus, reason);

    /// <inheritdoc/>
    public async Task<bool> Requeue(string id) => await grains.GetGrain<IInboundDeliveryGrain>(id).Requeue() is not null;

    /// <inheritdoc/>
    public Task<InboundDelivery?> Get(string id) => grains.GetGrain<IInboundDeliveryGrain>(id).Get();

    /// <inheritdoc/>
    public async Task<IReadOnlyList<InboundDelivery>> List(InboundStatus? status = null, int limit = 200)
    {
        var listed = new List<InboundDelivery>();
        foreach (var id in await Index.Recent(InboundIndexGrain.Retained))
        {
            if (await Get(id) is not { } delivery || (status is not null && delivery.Status != status)) continue;
            listed.Add(delivery);
            if (listed.Count >= limit) break;
        }

        return listed;
    }
}
