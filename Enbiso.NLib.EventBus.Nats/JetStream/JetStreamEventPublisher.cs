using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using NATS.Client.JetStream;
using Polly;
using Polly.Retry;

namespace Enbiso.NLib.EventBus.Nats.JetStream
{
    public class JetStreamEventPublisher: IEventPublisher
    {
        private readonly NatsEventBusConnection _connection;
        private readonly JetStreamStreams _streams;
        private readonly NatsOptions _options;
        private readonly ResiliencePipeline _retry = ResiliencePipeline.Empty;

        public JetStreamEventPublisher(NatsEventBusConnection connection, JetStreamStreams streams,
            IOptions<NatsOptions> options, ILogger<JetStreamEventPublisher> logger)
        {
            _connection = connection;
            _streams = streams;
            _options = options.Value;
            if (_options.PublishRetryCount > 0)
                _retry = new ResiliencePipelineBuilder().AddRetry(new RetryStrategyOptions
                {
                    ShouldHandle = new PredicateBuilder().Handle<NatsException>(e => e is not NatsJSApiException),
                    MaxRetryAttempts = _options.PublishRetryCount,
                    BackoffType = DelayBackoffType.Exponential,
                    Delay = TimeSpan.FromSeconds(1),
                    OnRetry = args =>
                    {
                        logger.LogWarning(args.Outcome.Exception, "Publishing to JetStream failed. Trying again");
                        _streams.Forget();
                        return default;
                    }
                }).Build();
        }

        /// <summary>
        /// Publish an event, and wait until the stream has stored it
        /// </summary>
        public async Task Publish<TEvent>(TEvent @event, string exchange, string eventType, CancellationToken cancellationToken) where TEvent : IEvent
        {
            exchange ??= _options.PublishExchange ?? _options.Exchanges?.FirstOrDefault();
            var subject = $"{exchange}.{eventType ?? @event.GetType().Name}";
            var body = JsonSerializer.SerializeToUtf8Bytes(@event, @event.GetType());

            await _retry.ExecuteAsync(async token =>
            {
                await _streams.EnsureExchange(exchange, token);
                var ack = await _connection.JetStream.PublishAsync(subject, body, cancellationToken: token);
                ack.EnsureSuccess();
            }, cancellationToken);
        }
    }
}
