using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;

namespace Enbiso.NLib.EventBus.Nats.JetStream;

/// <summary>
/// Creates streams and consumers that don't exist yet. Existing ones are left as they are.
/// </summary>
public class JetStreamStreams
{
    private const int NotFound = 404;
    private readonly INatsJSContext _jetStream;
    private readonly ConcurrentDictionary<string, bool> _known = new();

    public JetStreamStreams(NatsEventBusConnection connection)
    {
        _jetStream = connection.JetStream;
    }

    /// <summary>
    /// Stream of an exchange. Events are held in memory until every consumer has them.
    /// </summary>
    public Task EnsureExchange(string exchange, CancellationToken token) => Ensure(
        new StreamConfig(exchange, [$"{exchange}.>"])
        {
            Storage = StreamConfigStorage.Memory,
            Retention = StreamConfigRetention.Interest
        }, token);

    /// <summary>
    /// Stream for failed events. They are kept on disk until removed.
    /// </summary>
    public Task EnsureDeadLetter(string stream, CancellationToken token) => Ensure(
        new StreamConfig(stream, [$"{stream}.>"])
        {
            Storage = StreamConfigStorage.File,
            Retention = StreamConfigRetention.Limits
        }, token);

    public async Task<INatsJSConsumer> EnsureConsumer(string exchange, string name, CancellationToken token)
    {
        try
        {
            return await _jetStream.GetConsumerAsync(exchange, name, token);
        }
        catch (NatsJSApiException e) when (e.Error.Code == NotFound)
        {
            return await _jetStream.CreateOrUpdateConsumerAsync(exchange, new ConsumerConfig(name)
            {
                FilterSubject = $"{exchange}.>",
                AckPolicy = ConsumerConfigAckPolicy.Explicit
            }, token);
        }
    }

    /// <summary>
    /// Look the streams up again, because one may have been removed
    /// </summary>
    public void Forget() => _known.Clear();

    private async Task Ensure(StreamConfig config, CancellationToken token)
    {
        if (_known.ContainsKey(config.Name!)) return;
        try
        {
            await _jetStream.GetStreamAsync(config.Name, cancellationToken: token);
        }
        catch (NatsJSApiException e) when (e.Error.Code == NotFound)
        {
            await _jetStream.CreateStreamAsync(config, token);
        }
        _known[config.Name] = true;
    }
}
