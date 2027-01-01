using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace Enbiso.NLib.EventBus.Nats;

public class NatsEventPublisher: IEventPublisher
{
    private readonly NatsEventBusConnection _connection;
    private readonly NatsOptions _options;

    public NatsEventPublisher(NatsEventBusConnection connection, IOptions<NatsOptions> options)
    {
        _connection = connection;
        _options = options.Value;
    }

    /// <summary>
    /// Publish an event, and wait until the server has received it
    /// </summary>
    public async Task Publish<TEvent>(TEvent @event, string exchange, string eventType, CancellationToken cancellationToken) where TEvent : IEvent
    {
        exchange ??= _options.PublishExchange ?? _options.Exchanges?.FirstOrDefault();
        var subject = $"{exchange}.{eventType ?? @event.GetType().Name}";
        var body = JsonSerializer.SerializeToUtf8Bytes(@event, @event.GetType());

        await _connection.Client.PublishAsync(subject, body, cancellationToken: cancellationToken);
        await _connection.Client.PingAsync(cancellationToken);
    }
}
