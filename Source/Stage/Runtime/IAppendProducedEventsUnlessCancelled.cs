// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Stage.Runtime;

/// <summary>
/// Defines the system that appends the events a modeled command produces, unless the command is cancelled before they are sent.
/// </summary>
/// <remarks>
/// An <see cref="IAppendProducedEvents"/> that also implements this interface is called through it; other appenders
/// keep being called without the cancellation token.
/// </remarks>
public interface IAppendProducedEventsUnlessCancelled
{
    /// <summary>
    /// Appends events to the event log of the running event store, unless cancelled before they are sent.
    /// </summary>
    /// <param name="eventSourceId">The event source to append to.</param>
    /// <param name="events">The events to append, in order.</param>
    /// <param name="identity">The identity that caused the command, recorded as the causing identity of the events.</param>
    /// <param name="cancellationToken">Cancels the waits before the events are sent; once sent, an append is not cancelled.</param>
    /// <returns>Awaitable task.</returns>
    /// <exception cref="OperationCanceledException">The command was cancelled before the events were sent; nothing was appended.</exception>
    /// <exception cref="ProducedEventConstraintRejected">A constraint rejected the events; nothing was appended.</exception>
    /// <exception cref="ProducedEventAppendRejected">The event store rejected the events for any other reason; nothing was appended.</exception>
    Task Append(string eventSourceId, IReadOnlyList<ProducedEventPayload> events, IReadOnlyDictionary<string, string> identity, CancellationToken cancellationToken);
}
