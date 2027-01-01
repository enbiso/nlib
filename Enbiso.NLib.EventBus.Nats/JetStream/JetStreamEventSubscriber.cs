using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using NATS.Client.JetStream;

namespace Enbiso.NLib.EventBus.Nats.JetStream
{
    public class JetStreamEventSubscriber: IEventSubscriber
    {
        private static readonly TimeSpan RestartDelay = TimeSpan.FromSeconds(1);

        private readonly NatsEventBusConnection _connection;
        private readonly JetStreamStreams _streams;
        private readonly IEventProcessor _eventProcessor;
        private readonly NatsOptions _options;
        private readonly EventBusOptions _eventBusOptions;
        private readonly ILogger _logger;
        private readonly CancellationTokenSource _disposed = new();

        public JetStreamEventSubscriber(NatsEventBusConnection connection, JetStreamStreams streams,
            IOptions<NatsOptions> options, IOptions<EventBusOptions> eventBusOptions, IEventProcessor eventProcessor,
            ILogger<JetStreamEventSubscriber> logger)
        {
            _connection = connection;
            _streams = streams;
            _eventProcessor = eventProcessor;
            _options = options.Value;
            _eventBusOptions = eventBusOptions.Value;
            _logger = logger;
        }

        /// <summary>
        /// Start receiving events. They stop when the token is cancelled.
        /// </summary>
        public async Task Subscribe(CancellationToken token = default)
        {
            var stop = CancellationTokenSource.CreateLinkedTokenSource(token, _disposed.Token).Token;
            foreach (var exchange in _options.Exchanges ?? Array.Empty<string>())
            {
                var consumer = await GetConsumer(exchange, stop);
                for (var i = 0; i < Math.Max(1, _eventBusOptions.MaxConcurrency); i++)
                    _ = Task.Run(() => Consume(consumer, exchange, stop), CancellationToken.None);
            }
        }

        private async Task<INatsJSConsumer> GetConsumer(string exchange, CancellationToken token)
        {
            await _streams.EnsureExchange(exchange, token);
            return await _streams.EnsureConsumer(exchange, $"{_options.Client}_{exchange}", token);
        }

        private async Task Consume(INatsJSConsumer consumer, string exchange, CancellationToken stop)
        {
            var consumeOptions = new NatsJSConsumeOpts
            {
                MaxMsgs = Math.Max(1, _options.PollBatchSize),
                // the server doesn't accept less than a second
                Expires = TimeSpan.FromMilliseconds(Math.Max(1000, _options.PollWaitMills))
            };

            while (!stop.IsCancellationRequested)
            {
                try
                {
                    consumer ??= await GetConsumer(exchange, stop);
                    await foreach (var message in consumer.ConsumeAsync<byte[]>(opts: consumeOptions, cancellationToken: stop))
                        await Process(message, EventName.FromSubject(message.Subject, exchange), stop);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception e)
                {
                    // for example, a stream in memory is gone after the server restarts
                    _logger.LogError(e, "Consuming {Exchange} failed. Trying again", exchange);
                }

                _streams.Forget();
                consumer = null;
                await Task.Delay(RestartDelay, stop).ContinueWith(_ => { }, CancellationToken.None);
            }
        }

        private async Task Process(INatsJSMsg<byte[]> message, string eventName, CancellationToken stop)
        {
            try
            {
                await _eventProcessor.ProcessEvent(eventName, message.Data ?? []);
            }
            catch (EventProcessingException e)
            {
                await DeadLetter(message, eventName, e, stop);
            }

            await message.AckAsync(cancellationToken: stop);
        }

        private async Task DeadLetter(INatsJSMsg<byte[]> message, string eventName, EventProcessingException error, CancellationToken stop)
        {
            var stream = _options.DeadLetterStream ?? $"{_options.Client}-dead-letter".Replace('.', '-');
            await _streams.EnsureDeadLetter(stream, stop);

            var headers = new NatsHeaders
            {
                ["x-event-name"] = eventName,
                ["x-subject"] = message.Subject,
                ["x-error"] = SingleLineAscii(error.InnerException?.Message ?? error.Message)
            };
            var ack = await _connection.JetStream.PublishAsync($"{stream}.{eventName}", message.Data ?? [],
                headers: headers, cancellationToken: stop);
            ack.EnsureSuccess();
            _logger.LogWarning("Moved {EventName} to {DeadLetterStream}", eventName, stream);
        }

        // NATS header values can't contain line breaks or non-ASCII characters
        private static string SingleLineAscii(string value) =>
            string.Concat(value.Select(c => c is >= ' ' and <= '~' ? c : ' '));

        public void Dispose() => _disposed.Cancel();
    }
}
