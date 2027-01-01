using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NATS.Client.Core;

namespace Enbiso.NLib.EventBus.Nats;

public class NatsEventSubscriber: IEventSubscriber
{
    private readonly NatsEventBusConnection _connection;
    private readonly IEventProcessor _eventProcessor;
    private readonly NatsOptions _options;
    private readonly EventBusOptions _eventBusOptions;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _disposed = new();

    public NatsEventSubscriber(NatsEventBusConnection connection, IOptions<NatsOptions> options,
        IOptions<EventBusOptions> eventBusOptions, IEventProcessor eventProcessor, ILogger<NatsEventSubscriber> logger)
    {
        _connection = connection;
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
            var subscription = await _connection.Client.SubscribeCoreAsync<byte[]>($"{exchange}.>", _options.Client,
                cancellationToken: stop);
            for (var i = 0; i < Math.Max(1, _eventBusOptions.MaxConcurrency); i++)
                _ = Task.Run(() => Read(subscription, exchange, stop), CancellationToken.None);
        }
        // the server has handled the subscriptions once it answers
        await _connection.Client.PingAsync(stop);
    }

    private async Task Read(INatsSub<byte[]> subscription, string exchange, CancellationToken stop)
    {
        try
        {
            await foreach (var message in subscription.Msgs.ReadAllAsync(stop))
            {
                var eventName = EventName.FromSubject(message.Subject, exchange);
                try
                {
                    await _eventProcessor.ProcessEvent(eventName, message.Data ?? []);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Dropped {EventName}. Core NATS has no dead-letter queue", eventName);
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
    }

    public void Dispose() => _disposed.Cancel();
}

internal static class EventName
{
    public static string FromSubject(string subject, string exchange) =>
        subject.StartsWith(exchange + ".", StringComparison.Ordinal) ? subject[(exchange.Length + 1)..] : subject;
}
