using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace Enbiso.NLib.EventBus.RabbitMq
{
    public class RabbitMqBusPublisher: IEventPublisher
    {
        private readonly IRabbitMqConnection _connection;
        private readonly RabbitMqOption _options;
        private readonly ResiliencePipeline _retry;

        public RabbitMqBusPublisher(IRabbitMqConnection connection, IOptions<RabbitMqOption> options, ILogger<RabbitMqBusPublisher> logger)
        {
            _connection = connection;
            _options = options.Value;
            // the connection drops now and then. Access denied, not found and wrong arguments don't fix themselves
            _retry = Retry.Build(_options.PublishRetryCount,
                new PredicateBuilder().Handle<OperationInterruptedException>(e =>
                    e.ShutdownReason?.ReplyCode is not (Constants.AccessRefused or Constants.NotFound or Constants.PreconditionFailed)),
                logger, "Publishing to RabbitMQ failed. Trying again");
        }

        /// <summary>
        /// Publish an event, and wait until the broker confirms it
        /// </summary>
        public async Task Publish<TEvent>(TEvent @event, string exchange, string eventType, CancellationToken cancellationToken) where TEvent : IEvent
        {
            exchange ??= _options.PublishExchange ?? _options.Exchanges?.FirstOrDefault();
            eventType ??= @event.GetType().Name;
            var body = JsonSerializer.SerializeToUtf8Bytes(@event, @event.GetType());

            await _retry.ExecuteAsync(async token =>
            {
                await using var channel = await _connection.CreateChannelAsync(ConfirmedChannel, token);
                await channel.ExchangeDeclareAsync(exchange, ExchangeType.Direct, cancellationToken: token);
                await channel.BasicPublishAsync(exchange, eventType, body, token);
            }, cancellationToken);
        }

        internal static readonly CreateChannelOptions ConfirmedChannel =
            new(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);
    }
}
