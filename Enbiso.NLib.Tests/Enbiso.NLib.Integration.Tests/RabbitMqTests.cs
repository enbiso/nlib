using System.Text;
using Enbiso.NLib.EventBus;
using Enbiso.NLib.EventBus.RabbitMq;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;
using Xunit;

namespace Enbiso.NLib.Integration.Tests;

public class RabbitMqTests : IAsyncLifetime
{
    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4").Build();
    private readonly OrderPlacedHandler _handler = new();
    private ServiceProvider _provider;

    public async ValueTask InitializeAsync()
    {
        await _rabbit.StartAsync();
        var uri = new Uri(_rabbit.GetConnectionString());
        var user = uri.UserInfo.Split(':');
        var services = new ServiceCollection().AddLogging();
        services.AddEventBusRabbitMq(o =>
        {
            o.Server = uri.Host;
            o.Port = uri.Port;
            o.Username = user[0];
            o.Password = user[1];
            o.Client = "billing";
            o.Exchanges = ["orders"];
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

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _rabbit.DisposeAsync();
    }

    [Fact]
    public async Task Delivers_events_on_a_new_broker()
    {
        var sent = new OrderPlaced { Customer = "Ada" };

        await Publish(sent);

        Assert.Equal(sent.EventId, (await _handler.Received("Ada")).EventId);
    }

    [Fact]
    public async Task Moves_failed_and_malformed_events_to_the_dead_letter_queue_and_keeps_consuming()
    {
        await using var channel = await _provider.GetRequiredService<IRabbitMqConnection>().CreateChannelAsync();

        await Publish(new OrderPlaced { Customer = OrderPlacedHandler.Failing });
        var failed = await DeadLetter();
        await channel.BasicPublishAsync("orders", nameof(OrderPlaced), Encoding.UTF8.GetBytes("not json"));
        var malformed = await DeadLetter();
        await Publish(new OrderPlaced { Customer = "Grace" });
        await _handler.Received("Grace");

        Assert.Contains(OrderPlacedHandler.Failing, Encoding.UTF8.GetString(failed.Body.Span));
        Assert.Equal("Handler failed", Header(failed, "x-error"));
        Assert.Equal(nameof(OrderPlaced), Header(failed, "x-event-name"));
        Assert.Equal("not json", Encoding.UTF8.GetString(malformed.Body.Span));
    }

    [Fact]
    public async Task Publishing_does_not_leave_channels_open()
    {
        for (var i = 0; i < 20; i++) await Publish(new OrderPlaced { Customer = "Ada" });

        var result = await _rabbit.ExecAsync(["rabbitmqctl", "list_channels", "-q", "--no-table-headers", "pid"]);

        Assert.InRange(result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length, 1, 2);
    }

    [Fact]
    public async Task Consumer_restarts_after_its_queue_is_deleted_and_the_connection_drops()
    {
        await using (var channel = await _provider.GetRequiredService<IRabbitMqConnection>().CreateChannelAsync())
            await channel.QueueDeleteAsync("billing");
        await _rabbit.ExecAsync(["rabbitmqctl", "close_all_connections", "test"]);

        await Wait.For(async () =>
        {
            try { await Publish(new OrderPlaced { Customer = "Linus" }); } catch (Exception) { return null; }
            return await _handler.TryReceived("Linus");
        });
    }

    private Task Publish(OrderPlaced @event) =>
        _provider.GetRequiredService<IEventService>().PublishToBus(@event);

    private Task<BasicGetResult> DeadLetter() => Wait.For(async () =>
    {
        // reading a queue that doesn't exist yet closes the channel, so declare it the same way
        await using var channel = await _provider.GetRequiredService<IRabbitMqConnection>().CreateChannelAsync();
        await channel.QueueDeclareAsync("billing.dead-letter", durable: true, exclusive: false, autoDelete: false);
        return await channel.BasicGetAsync("billing.dead-letter", autoAck: true);
    });

    private static string Header(BasicGetResult message, string name) =>
        Encoding.UTF8.GetString((byte[])message.BasicProperties.Headers[name]);
}
