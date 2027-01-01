using System;

namespace Enbiso.NLib.EventBus;

/// <summary>
/// What to do with a received event that can't be processed
/// </summary>
public enum EventFailureMode
{
    /// <summary>
    /// Log the error and drop the event
    /// </summary>
    Discard,

    /// <summary>
    /// Retry the failed handler, then move the event to the broker's dead-letter queue.
    /// Brokers without one (core NATS) log the error and drop the event.
    /// </summary>
    DeadLetter
}

/// <summary>
/// Event processing options
/// </summary>
public class EventBusOptions
{
    /// <summary>
    /// What to do with a received event that can't be processed
    /// </summary>
    public EventFailureMode FailureMode { get; set; } = EventFailureMode.DeadLetter;

    /// <summary>
    /// How many events of a subscription are processed at the same time. Events keep their order only when this is 1.
    /// </summary>
    public int MaxConcurrency { get; set; } = 1;

    /// <summary>
    /// How many times a handler is called before the event counts as failed. Used by <see cref="EventFailureMode.DeadLetter"/>.
    /// </summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>
    /// Delay before the second attempt. It doubles for every further attempt.
    /// </summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);
}
