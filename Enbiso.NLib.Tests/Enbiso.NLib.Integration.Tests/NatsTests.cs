using System.Text;
using Enbiso.NLib.EventBus;
using Enbiso.NLib.EventBus.Nats;
using Microsoft.Extensions.DependencyInjection;
using NATS.Client;
using NATS.Client.JetStream;
using Testcontainers.Nats;
using Xunit;

namespace Enbiso.NLib.Integration.Tests;

public class NatsTests : IAsyncLifetime
{
    private readonly NatsContainer _nats = new NatsBuilder("nats:2").Build();
    private readonly OrderPlacedHandler _handler = new();
    private ServiceProvider _provider;

    public async ValueTask InitializeAsync() => await _nats.StartAsync();

    public async ValueTask DisposeAsync()
    {
        if (_provider != null) await _provider.DisposeAsync();
        await _nats.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delivers_events_and_survives_malformed_ones(bool jetStream)
    {
        await Start(jetStream);
        var sent = new OrderPlaced { Customer = "Ada" };

        PublishRaw("not json");
        await Publish(sent);

        Assert.Equal(sent.EventId, (await _handler.Received("Ada")).EventId);
    }

    [Fact]
    public async Task JetStream_moves_failed_events_to_the_dead_letter_stream()
    {
        await Start(jetStream: true);

        await Publish(new OrderPlaced { Customer = OrderPlacedHandler.Failing });
        await Publish(new OrderPlaced { Customer = "Grace" });
        await _handler.Received("Grace");

        var management = Connection.CreateJetStreamManagementContext();
        var message = await Wait.For(() => management.GetStreamNames().Contains("billing-dead-letter") &&
                                           management.GetStreamInfo("billing-dead-letter").State.Messages > 0
            ? management.GetMessage("billing-dead-letter", 1)
            : null);
        Assert.Equal("billing-dead-letter.OrderPlaced", message.Subject);
        Assert.Equal("Handler failed", message.Headers["x-error"]);
        Assert.Contains(OrderPlacedHandler.Failing, Encoding.UTF8.GetString(message.Data));
    }

    private IConnection Connection => _provider.GetRequiredService<INatsConnection>().GetConnection();

    private Task Publish(OrderPlaced @event) =>
        _provider.GetRequiredService<IEventService>().PublishToBus(@event);

    private void PublishRaw(string body) => Connection.Publish("orders.OrderPlaced", Encoding.UTF8.GetBytes(body));

    private async Task Start(bool jetStream)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddEventBusNats(o =>
        {
            o.Servers = [_nats.GetConnectionString()];
            o.Client = "billing";
            o.Exchanges = ["orders"];
            o.EnableJetStream = jetStream;
        });
        services.AddEventBus(o =>
        {
            o.FailureMode = EventFailureMode.DeadLetter;
            o.RetryDelay = TimeSpan.FromMilliseconds(10);
        });
        services.AddSingleton<IEventHandler>(_handler);
        _provider = services.BuildServiceProvider();
        await _provider.GetRequiredService<IEventSubscriptionService>().SubscribeAll();
    }
}
