using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using NATS.Client.JetStream;

namespace Enbiso.NLib.EventBus.Nats;

/// <summary>
/// Connection shared by the publisher and the subscriber. It is opened on first use. The NATS client waits for the
/// server when it isn't up yet, and restores the connection and its subscriptions when it drops.
/// </summary>
public class NatsEventBusConnection : IAsyncDisposable, IDisposable
{
    private readonly NatsConnection _connection;
    private bool _disposed;

    public NatsEventBusConnection(IOptions<NatsOptions> options, ILoggerFactory loggerFactory)
    {
        var settings = options.Value;
        var logger = loggerFactory.CreateLogger<NatsEventBusConnection>();

        var opts = NatsOpts.Default with
        {
            Name = settings.Client ?? NatsOpts.Default.Name,
            LoggerFactory = loggerFactory,
            RetryOnInitialConnect = true,
            // events wait here while a handler is busy. The client drops them when it is full
            SubPendingChannelCapacity = 65536,
            AuthOpts = new NatsAuthOpts
            {
                Username = NullIfEmpty(settings.Username),
                Password = NullIfEmpty(settings.Password),
                Token = NullIfEmpty(settings.Token)
            }
        };
        if (settings.Servers is { Length: > 0 }) opts = opts with { Url = string.Join(",", settings.Servers) };

        _connection = new NatsConnection(opts);
        _connection.ConnectionDisconnected += (_, _) =>
        {
            if (!_disposed) logger.LogWarning("NATS connection lost. Trying to reconnect");
            return default;
        };
        _connection.MessageDropped += (_, args) =>
        {
            logger.LogError("Dropped an event on {Subject}, because {Pending} others are waiting", args.Subject, args.Pending);
            return default;
        };
        JetStream = new NatsJSContext(_connection);
    }

    /// <summary>
    /// NATS client
    /// </summary>
    public INatsConnection Client => _connection;

    /// <summary>
    /// JetStream client
    /// </summary>
    public INatsJSContext JetStream { get; }

    private static string NullIfEmpty(string value) => string.IsNullOrEmpty(value) ? null : value;

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _connection.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}
