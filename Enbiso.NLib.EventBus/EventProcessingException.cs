using System;
using System.Collections.Generic;

namespace Enbiso.NLib.EventBus;

/// <summary>
/// Thrown when an event can't be processed and the failure mode is <see cref="EventFailureMode.DeadLetter"/>
/// </summary>
public class EventProcessingException : AggregateException
{
    /// <summary>
    /// Name of the event
    /// </summary>
    public string EventName { get; }

    /// <summary>
    /// Create the exception
    /// </summary>
    public EventProcessingException(string eventName, IEnumerable<Exception> errors)
        : base($"Event {eventName} could not be processed", errors)
    {
        EventName = eventName;
    }
}
