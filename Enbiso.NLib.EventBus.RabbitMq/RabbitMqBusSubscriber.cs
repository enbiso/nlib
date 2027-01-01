using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Enbiso.NLib.EventBus.RabbitMq
{
    public class RabbitMqBusSubscriber: IEventSubscriber
    {
        private IModel _consumerChannel;
        private readonly IRabbitMqConnection _connection;
        private readonly IEventProcessor _eventProcessor;
        private readonly ILogger _logger;
        private readonly string _queueName;
        private readonly string _deadLetterQueue;
        private readonly IEnumerable<string> _exchanges;
        private readonly HashSet<string> _eventNames = new();
        private readonly object _sync = new();

        public RabbitMqBusSubscriber(IRabbitMqConnection connection, IEventProcessor eventProcessor,
            IOptions<RabbitMqOption> optionWrap, IEventTypeManager eventTypeManager)
            : this(connection, eventProcessor, optionWrap, eventTypeManager, NullLogger<RabbitMqBusSubscriber>.Instance)
        {
        }

        public RabbitMqBusSubscriber(IRabbitMqConnection connection, IEventProcessor eventProcessor,
            IOptions<RabbitMqOption> optionWrap, IEventTypeManager eventTypeManager, ILogger<RabbitMqBusSubscriber> logger)
        {
            var option = optionWrap.Value;
            _queueName = option.Client;
            _deadLetterQueue = option.DeadLetterQueue ?? $"{option.Client}.dead-letter";
            _exchanges = option.Exchanges ?? Array.Empty<string>();

            _connection = connection;
            _eventProcessor = eventProcessor;
            _logger = logger;

            eventTypeManager.OnEventTypeAdded((_, args) => AddBinding(args.EventType.Name));
        }

        /// <summary>
        /// Bind the queue to an event. Events added before <see cref="Subscribe"/> are bound once the queue exists.
        /// </summary>
        private void AddBinding(string eventName)
        {
            lock (_sync)
            {
                if (!_eventNames.Add(eventName) || _consumerChannel == null) return;
                using var channel = _connection.CreateModel();
                Bind(channel, eventName);
            }
        }

        private void Bind(IModel channel, string eventName)
        {
            foreach (var exchange in _exchanges)
                channel.QueueBind(queue: _queueName, exchange: exchange, routingKey: eventName);
        }

        private void StartConsumer()
        {
            lock (_sync)
            {
                var channel = _connection.CreateModel();
                foreach (var exchange in _exchanges)
                    channel.ExchangeDeclare(exchange: exchange, type: "direct");

                channel.QueueDeclare(queue: _queueName, durable: true, exclusive: false, autoDelete: false, arguments: null);
                foreach (var eventName in _eventNames)
                    Bind(channel, eventName);

                channel.CallbackException += (_, ea) =>
                {
                    _logger.LogError(ea.Exception, "RabbitMQ consumer channel failed. Restarting the consumer");
                    channel.Dispose();
                    StartConsumer();
                };

                var consumer = new EventingBasicConsumer(channel);
                consumer.Received += async (_, ea) => await OnReceived(channel, ea);
                _consumerChannel = channel;
                channel.BasicConsume(queue: _queueName, autoAck: false, consumer: consumer);
            }
        }

        /// <summary>
        /// Runs as async void, so nothing may be thrown from here
        /// </summary>
        private async Task OnReceived(IModel channel, BasicDeliverEventArgs ea)
        {
            try
            {
                // the client reuses the buffer after the first await
                var body = ea.Body.ToArray();
                try
                {
                    await _eventProcessor.ProcessEvent(ea.RoutingKey, body);
                }
                catch (EventProcessingException e)
                {
                    DeadLetter(ea, body, e);
                }

                lock (channel)
                    channel.BasicAck(ea.DeliveryTag, multiple: false);
            }
            catch (Exception e)
            {
                // not acknowledged, so the broker delivers it again when the channel is reopened
                _logger.LogError(e, "Unable to complete {EventName}", ea.RoutingKey);
            }
        }

        private void DeadLetter(BasicDeliverEventArgs ea, byte[] body, EventProcessingException error)
        {
            using var channel = _connection.CreateModel();
            channel.ConfirmSelect();
            channel.QueueDeclare(queue: _deadLetterQueue, durable: true, exclusive: false, autoDelete: false, arguments: null);

            var properties = channel.CreateBasicProperties();
            properties.Persistent = true;
            properties.Headers = new Dictionary<string, object>
            {
                ["x-event-name"] = ea.RoutingKey,
                ["x-exchange"] = ea.Exchange,
                ["x-error"] = error.InnerException?.Message ?? error.Message
            };
            channel.BasicPublish(exchange: "", routingKey: _deadLetterQueue, basicProperties: properties, body: body);
            channel.WaitForConfirmsOrDie(TimeSpan.FromSeconds(10));
            _logger.LogWarning("Moved {EventName} to {DeadLetterQueue}", ea.RoutingKey, _deadLetterQueue);
        }

        public void Dispose()
        {
            _consumerChannel?.Dispose();
        }

        public Task Subscribe(CancellationToken token = default)
        {
            StartConsumer();
            return Task.CompletedTask;
        }
    }
}
