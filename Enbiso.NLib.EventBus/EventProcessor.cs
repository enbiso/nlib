using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Enbiso.NLib.EventBus
{
    public interface IEventProcessor
    {
        Task ProcessEvent(string eventName, byte[] data);
        void AddEventHandler(IEventHandler handler);
    }

    public class EventProcessor: IEventProcessor
    {
        private readonly List<IEventHandler> _eventHandlers = new();
        private readonly ILogger _logger;
        private readonly IEventTypeManager _eventTypeManager;
        private readonly EventBusOptions _options;

        public EventProcessor(IEnumerable<IEventHandler> eventHandlers, ILogger<EventProcessor> logger,
            IEventTypeManager eventTypeManager)
            : this(eventHandlers, logger, eventTypeManager, Options.Create(new EventBusOptions()))
        {
        }

        public EventProcessor(IEnumerable<IEventHandler> eventHandlers, ILogger<EventProcessor> logger,
            IEventTypeManager eventTypeManager, IOptions<EventBusOptions> options)
        {
            _logger = logger;
            _eventTypeManager = eventTypeManager;
            _options = options.Value;
            foreach (var eventHandler in eventHandlers)
                AddEventHandler(eventHandler);
        }

        /// <summary>
        /// Run all handlers of an event. One failing handler doesn't stop the others.
        /// </summary>
        /// <exception cref="EventProcessingException">
        /// The event could not be processed and the failure mode is <see cref="EventFailureMode.DeadLetter"/>
        /// </exception>
        public async Task ProcessEvent(string eventName, byte[] data)
        {
            var errors = new List<Exception>();

            foreach (var eventHandler in _eventHandlers.Where(h => h.IsValidFor(eventName)))
            {
                try
                {
                    var @event = JsonSerializer.Deserialize(data, eventHandler.EventType);
                    await Handle(eventHandler, @event);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Error processing {EventName} with {EventType}", eventName, eventHandler.EventType);
                    errors.Add(e);
                }
            }

            if (errors.Count > 0 && _options.FailureMode == EventFailureMode.DeadLetter)
                throw new EventProcessingException(eventName, errors);
        }

        private async Task Handle(IEventHandler eventHandler, object @event)
        {
            var eventId = @event is IEvent iEvent ? iEvent.EventId : Guid.Empty;
            var maxAttempts = _options.FailureMode == EventFailureMode.DeadLetter ? _options.MaxAttempts : 1;

            for (var attempt = 1;; attempt++)
            {
                try
                {
                    _logger.LogTrace("Processing {EventType} {EventId}", eventHandler.EventType, eventId);
                    await eventHandler.Handle(@event);
                    return;
                }
                catch (Exception e) when (attempt < maxAttempts)
                {
                    _logger.LogWarning(e, "Attempt {Attempt} of {MaxAttempts} failed for {EventType} {EventId}",
                        attempt, maxAttempts, eventHandler.EventType, eventId);
                    await Task.Delay(_options.RetryDelay * Math.Pow(2, attempt - 1));
                }
            }
        }

        public void AddEventHandler(IEventHandler handler)
        {
            _eventHandlers.Add(handler);
            _eventTypeManager.Add(handler.EventType);
        }
    }
}
