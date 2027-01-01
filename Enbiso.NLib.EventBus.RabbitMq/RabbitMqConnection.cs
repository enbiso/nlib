using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace Enbiso.NLib.EventBus.RabbitMq
{
    /// <summary>
    /// Shared connection. It is opened on first use, and the RabbitMQ client restores it when it drops.
    /// </summary>
    public interface IRabbitMqConnection : IAsyncDisposable, IDisposable
    {
        /// <summary>
        /// The connection is open
        /// </summary>
        bool IsOpen { get; }

        /// <summary>
        /// Create a channel. The caller disposes it.
        /// </summary>
        Task<IChannel> CreateChannelAsync(CreateChannelOptions options = null, CancellationToken cancellationToken = default);
    }

    public class RabbitMqConnection : IRabbitMqConnection
    {
        private readonly ConnectionFactory _factory;
        private readonly ILogger _logger;
        private readonly ResiliencePipeline _connectRetry;
        private readonly SemaphoreSlim _lock = new(1, 1);
        private volatile IConnection _connection;
        private volatile bool _disposed;

        public RabbitMqConnection(ILogger<RabbitMqConnection> logger, IOptions<RabbitMqOption> option)
        {
            _logger = logger;
            var options = option.Value;
            _factory = new ConnectionFactory
            {
                HostName = options.Server ?? throw new ArgumentException("Server is required", nameof(option)),
                Port = options.Port,
                ClientProvidedName = options.Client
            };
            if (!string.IsNullOrEmpty(options.Username)) _factory.UserName = options.Username;
            if (!string.IsNullOrEmpty(options.Password)) _factory.Password = options.Password;
            if (!string.IsNullOrEmpty(options.VirtualHost)) _factory.VirtualHost = options.VirtualHost;

            _connectRetry = Retry.Build(options.RetryCount, new PredicateBuilder().Handle<BrokerUnreachableException>(),
                _logger, "RabbitMQ is unreachable. Trying again");
        }

        public bool IsOpen => _connection is { IsOpen: true };

        public async Task<IChannel> CreateChannelAsync(CreateChannelOptions options = null,
            CancellationToken cancellationToken = default)
        {
            var connection = _connection ?? await Connect(cancellationToken);
            return await connection.CreateChannelAsync(options, cancellationToken);
        }

        private async Task<IConnection> Connect(CancellationToken cancellationToken)
        {
            await _lock.WaitAsync(cancellationToken);
            try
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_connection != null) return _connection;

                var connection = await _connectRetry.ExecuteAsync(
                    async token => await _factory.CreateConnectionAsync(token), cancellationToken);
                connection.ConnectionShutdownAsync += (_, args) =>
                {
                    if (!_disposed) _logger.LogWarning("RabbitMQ connection lost: {Reason}", args.ReplyText);
                    return Task.CompletedTask;
                };
                connection.RecoverySucceededAsync += (_, _) =>
                {
                    _logger.LogInformation("RabbitMQ connection restored");
                    return Task.CompletedTask;
                };
                _logger.LogInformation("Connected to RabbitMQ at {Host}", connection.Endpoint.HostName);
                return _connection = connection;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed) return;
            _disposed = true;
            if (_connection != null) await _connection.DisposeAsync();
            GC.SuppressFinalize(this);
        }

        public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    internal static class Retry
    {
        public static ResiliencePipeline Build(int count, PredicateBuilder<object> shouldHandle, ILogger logger, string message)
        {
            if (count < 1) return ResiliencePipeline.Empty;
            return new ResiliencePipelineBuilder().AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = shouldHandle,
                MaxRetryAttempts = count,
                BackoffType = DelayBackoffType.Exponential,
                Delay = TimeSpan.FromSeconds(2),
                OnRetry = args =>
                {
                    logger.LogWarning(args.Outcome.Exception, "{Message}", message);
                    return default;
                }
            }).Build();
        }
    }
}
