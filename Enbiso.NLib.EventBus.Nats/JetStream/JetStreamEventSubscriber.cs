using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NATS.Client;
using NATS.Client.JetStream;

namespace Enbiso.NLib.EventBus.Nats.JetStream
{
    public class JetStreamEventSubscriber: IEventSubscriber
    {
        private readonly IJetStreamConnection _jsConnection;
        private readonly INatsConnection _natsConnection;
        private readonly IEventProcessor _eventProcessor;
        private readonly NatsOptions _options;
        private readonly ILogger _logger;
        private readonly CancellationTokenSource _disposed = new();

        public JetStreamEventSubscriber(IJetStreamConnection jsConnection, IOptions<NatsOptions> options,
            IEventProcessor eventProcessor, INatsConnection natsConnection)
            : this(jsConnection, options, eventProcessor, natsConnection, NullLogger<JetStreamEventSubscriber>.Instance)
        {
        }

        public JetStreamEventSubscriber(IJetStreamConnection jsConnection, IOptions<NatsOptions> options,
            IEventProcessor eventProcessor, INatsConnection natsConnection, ILogger<JetStreamEventSubscriber> logger)
        {
            _jsConnection = jsConnection;
            _eventProcessor = eventProcessor;
            _natsConnection = natsConnection;
            _options = options.Value;
            _logger = logger;
        }

        public void Dispose()
        {
            _disposed.Cancel();
            _natsConnection?.Dispose();
            _jsConnection?.Dispose();
        }

        public Task Subscribe(CancellationToken token = default)
        {
            var stop = CancellationTokenSource.CreateLinkedTokenSource(token, _disposed.Token).Token;
            _jsConnection.Connected += conn =>
            {
                foreach (var exchange in _options.Exchanges ?? Array.Empty<string>())
                {
                    _jsConnection.VerifyJetStream(exchange);

                    var js = _jsConnection.GetJetStream();
                    var pullOptions = PullSubscribeOptions.Builder()
                        .WithDurable($"{_options.Client}_{exchange}")
                        .Build();
                    var sub = js.PullSubscribe($"{exchange}.>", pullOptions);

                    Task.Run(() => Poll(conn, sub, exchange, stop), stop);
                }
            };
            _natsConnection.VerifyConnection();
            return Task.CompletedTask;
        }

        private async Task Poll(IConnection connection, IJetStreamPullSubscription subscription, string exchange,
            CancellationToken stop)
        {
            // a closed connection never comes back. The Connected event starts a new poll for its replacement
            while (!stop.IsCancellationRequested && !connection.IsClosed())
            {
                try
                {
                    foreach (var message in subscription.Fetch(_options.PollBatchSize, _options.PollWaitMills))
                        await Process(message, GetEventName(message.Subject, exchange));
                }
                catch (Exception e) when (!stop.IsCancellationRequested)
                {
                    _logger.LogError(e, "Polling {Exchange} failed. Trying again", exchange);
                    await Task.Delay(TimeSpan.FromSeconds(1), stop);
                }
            }
        }

        private async Task Process(Msg message, string eventName)
        {
            try
            {
                await _eventProcessor.ProcessEvent(eventName, message.Data);
            }
            catch (EventProcessingException e)
            {
                DeadLetter(message, eventName, e);
            }

            message.Ack();
        }

        private void DeadLetter(Msg message, string eventName, EventProcessingException error)
        {
            var stream = _options.DeadLetterStream ?? $"{_options.Client}-dead-letter".Replace('.', '-');
            _jsConnection.VerifyDeadLetterStream(stream);

            var headers = new MsgHeader
            {
                ["x-event-name"] = eventName,
                ["x-subject"] = message.Subject,
                ["x-error"] = SingleLineAscii(error.InnerException?.Message ?? error.Message)
            };
            _jsConnection.GetJetStream().Publish(new Msg($"{stream}.{eventName}", null, headers, message.Data));
            _logger.LogWarning("Moved {EventName} to {DeadLetterStream}", eventName, stream);
        }

        // NATS header values can't contain line breaks or non-ASCII characters
        private static string SingleLineAscii(string value)
        {
            var result = new StringBuilder(value.Length);
            foreach (var c in value)
                result.Append(c is >= ' ' and <= '~' ? c : ' ');
            return result.ToString();
        }

        private static string GetEventName(string subject, string exchange) =>
            subject.StartsWith(exchange)
                ? subject[(exchange.Length + 1)..]
                : subject;
    }
}
