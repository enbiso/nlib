using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Enbiso.NLib.EventBus.RabbitMq
{
    public class RabbitMqBusSubscriber: IEventSubscriber
    {
        private static readonly TimeSpan RestartDelay = TimeSpan.FromSeconds(1);

        private readonly IRabbitMqConnection _connection;
        private readonly IEventProcessor _eventProcessor;
        private readonly ILogger _logger;
        private readonly string _queueName;
        private readonly string _deadLetterQueue;
        private readonly IReadOnlyCollection<string> _exchanges;
        private readonly ushort _concurrency;
        private readonly HashSet<string> _eventNames = new();
        private readonly SemaphoreSlim _lock = new(1, 1);
        private readonly CancellationTokenSource _disposed = new();
        private IChannel _channel;

        public RabbitMqBusSubscriber(IRabbitMqConnection connection, IEventProcessor eventProcessor,
            IOptions<RabbitMqOption> options, IOptions<EventBusOptions> eventBusOptions,
            IEventTypeManager eventTypeManager, ILogger<RabbitMqBusSubscriber> logger)
        {
            var option = options.Value;
            _queueName = option.Client;
            _deadLetterQueue = option.DeadLetterQueue ?? $"{option.Client}.dead-letter";
            _exchanges = option.Exchanges ?? Array.Empty<string>();
            _concurrency = (ushort)Math.Clamp(eventBusOptions.Value.MaxConcurrency, 1, 1000);

            _connection = connection;
            _eventProcessor = eventProcessor;
            _logger = logger;

            // the event type manager has no async API. This only waits for the broker when an event is added after Subscribe
            eventTypeManager.OnEventTypeAdded((_, args) =>
                AddBinding(args.EventType.Name).ConfigureAwait(false).GetAwaiter().GetResult());
        }

        public Task Subscribe(CancellationToken token = default) => StartConsumer(token);

        /// <summary>
        /// Bind the queue to an event. Events added before <see cref="Subscribe"/> are bound once the queue exists.
        /// </summary>
        private async Task AddBinding(string eventName)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!_eventNames.Add(eventName) || _channel == null) return;
                await using var channel = await _connection.CreateChannelAsync().ConfigureAwait(false);
                await Bind(channel, eventName, CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                _lock.Release();
            }
        }

        private async Task Bind(IChannel channel, string eventName, CancellationToken token)
        {
            foreach (var exchange in _exchanges)
                await channel.QueueBindAsync(_queueName, exchange, eventName, cancellationToken: token).ConfigureAwait(false);
        }

        private async Task StartConsumer(CancellationToken token)
        {
            await _lock.WaitAsync(token);
            try
            {
                if (_channel != null) await _channel.DisposeAsync();

                var channel = await _connection.CreateChannelAsync(new CreateChannelOptions(
                    publisherConfirmationsEnabled: false, publisherConfirmationTrackingEnabled: false,
                    consumerDispatchConcurrency: _concurrency), token);
                _channel = channel;

                foreach (var exchange in _exchanges)
                    await channel.ExchangeDeclareAsync(exchange, ExchangeType.Direct, cancellationToken: token);
                await channel.QueueDeclareAsync(_queueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: token);
                foreach (var eventName in _eventNames)
                    await Bind(channel, eventName, token);

                // events wait here while a handler retries, so leave the rest to other instances
                await channel.BasicQosAsync(0, (ushort)(_concurrency * 10), global: false, token);

                channel.ChannelShutdownAsync += (_, args) =>
                {
                    // when the connection itself drops, the client restores this channel and its consumer
                    if (args.Initiator != ShutdownInitiator.Application && _connection.IsOpen)
                        _ = RestartConsumer(args.ReplyText);
                    return Task.CompletedTask;
                };

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += (_, args) => OnReceived(channel, args);
                await channel.BasicConsumeAsync(_queueName, autoAck: false, consumer, token);
            }
            finally
            {
                _lock.Release();
            }
        }

        private async Task RestartConsumer(string reason)
        {
            _logger.LogError("RabbitMQ closed the consumer channel: {Reason}. Restarting the consumer", reason);
            while (!_disposed.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(RestartDelay, _disposed.Token);
                    await StartConsumer(_disposed.Token);
                    return;
                }
                catch (Exception e) when (!_disposed.IsCancellationRequested)
                {
                    _logger.LogError(e, "Unable to restart the consumer. Trying again");
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private async Task OnReceived(IChannel channel, BasicDeliverEventArgs args)
        {
            try
            {
                try
                {
                    await _eventProcessor.ProcessEvent(args.RoutingKey, args.Body.ToArray());
                }
                catch (EventProcessingException e)
                {
                    await DeadLetter(args, e);
                }

                await channel.BasicAckAsync(args.DeliveryTag, multiple: false);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Unable to complete {EventName}. It will be delivered again", args.RoutingKey);
                await Task.Delay(RestartDelay);
                // on a closed channel the broker has already put the event back in the queue
                if (channel.IsOpen) await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: true);
            }
        }

        private async Task DeadLetter(BasicDeliverEventArgs args, EventProcessingException error)
        {
            await using var channel = await _connection.CreateChannelAsync(RabbitMqBusPublisher.ConfirmedChannel);
            await channel.QueueDeclareAsync(_deadLetterQueue, durable: true, exclusive: false, autoDelete: false);

            var properties = new BasicProperties
            {
                Persistent = true,
                Headers = new Dictionary<string, object>
                {
                    ["x-event-name"] = args.RoutingKey,
                    ["x-exchange"] = args.Exchange,
                    ["x-error"] = error.InnerException?.Message ?? error.Message
                }
            };
            await channel.BasicPublishAsync(exchange: "", _deadLetterQueue, mandatory: true, properties, args.Body);
            _logger.LogWarning("Moved {EventName} to {DeadLetterQueue}", args.RoutingKey, _deadLetterQueue);
        }

        public void Dispose()
        {
            if (_disposed.IsCancellationRequested) return;
            _disposed.Cancel();
            _channel?.Dispose();
        }
    }
}
