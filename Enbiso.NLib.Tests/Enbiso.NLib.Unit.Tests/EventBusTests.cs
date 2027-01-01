using System.Text;
using System.Text.Json;
using Enbiso.NLib.EventBus;
using Enbiso.NLib.EventBus.RabbitMq;
using Enbiso.NLib.EventLogger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Enbiso.NLib.Unit.Tests;

public class EventBusTests
{
    private static readonly byte[] Valid = JsonSerializer.SerializeToUtf8Bytes(new Ping());
    private static readonly byte[] Malformed = Encoding.UTF8.GetBytes("not json");

    [Fact]
    public void Event_keeps_its_id_and_date_when_deserialised()
    {
        var sent = new Ping();

        var received = JsonSerializer.Deserialize<Ping>(JsonSerializer.Serialize(sent));

        Assert.Equal(sent.EventId, received.EventId);
        Assert.Equal(sent.EventCreationDate, received.EventCreationDate);
    }

    [Fact]
    public async Task Discard_mode_drops_malformed_and_failed_events()
    {
        var handler = new PingHandler(failures: int.MaxValue);
        var processor = Processor(EventFailureMode.Discard, handler);

        await processor.ProcessEvent(nameof(Ping), Malformed);
        await processor.ProcessEvent(nameof(Ping), Valid);

        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Dead_letter_mode_retries_until_the_handler_succeeds()
    {
        var handler = new PingHandler(failures: 2);

        await Processor(EventFailureMode.DeadLetter, handler).ProcessEvent(nameof(Ping), Valid);

        Assert.Equal(3, handler.Calls);
    }

    [Fact]
    public async Task Dead_letter_mode_throws_after_the_last_attempt_and_still_runs_other_handlers()
    {
        var failing = new PingHandler(failures: int.MaxValue);
        var working = new PingHandler(failures: 0);

        var error = await Assert.ThrowsAsync<EventProcessingException>(() =>
            Processor(EventFailureMode.DeadLetter, failing, working).ProcessEvent(nameof(Ping), Valid));

        Assert.Equal(nameof(Ping), error.EventName);
        Assert.Equal(3, failing.Calls);
        Assert.Equal(1, working.Calls);
    }

    [Fact]
    public async Task Dead_letter_mode_does_not_retry_malformed_events()
    {
        var handler = new PingHandler(failures: 0);

        await Assert.ThrowsAsync<EventProcessingException>(() =>
            Processor(EventFailureMode.DeadLetter, handler).ProcessEvent(nameof(Ping), Malformed));

        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public void RabbitMq_registration_includes_the_event_bus_and_keeps_the_event_logger()
    {
        var services = new ServiceCollection();
        services.AddEventLogger();
        services.AddEventBusRabbitMq(_ => { });

        Assert.Single(services, s => s.ServiceType == typeof(IEventProcessor));
        Assert.Equal(typeof(EventLoggerEventService),
            Assert.Single(services, s => s.ServiceType == typeof(IEventService)).ImplementationType);
    }

    [Fact]
    public async Task Options_reach_the_processor_through_dependency_injection()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<IEventHandler>(new PingHandler(failures: int.MaxValue));
        services.AddEventBus(o =>
        {
            o.FailureMode = EventFailureMode.DeadLetter;
            o.MaxAttempts = 1;
        });
        await using var provider = services.BuildServiceProvider();

        await Assert.ThrowsAsync<EventProcessingException>(() =>
            provider.GetRequiredService<IEventProcessor>().ProcessEvent(nameof(Ping), Valid));
    }

    [Fact]
    public void Failed_events_are_kept_by_default()
    {
        Assert.Equal(EventFailureMode.DeadLetter, new EventBusOptions().FailureMode);
    }

    private static EventProcessor Processor(EventFailureMode mode, params IEventHandler[] handlers) =>
        new(handlers, NullLogger<EventProcessor>.Instance, new EventTypeManager(), Options.Create(new EventBusOptions
        {
            FailureMode = mode,
            RetryDelay = TimeSpan.FromMilliseconds(1)
        }));

    private class Ping : Event;

    private class PingHandler(int failures) : Enbiso.NLib.EventBus.EventHandler<Ping>
    {
        public int Calls { get; private set; }

        protected override Task Handle(Ping @event) =>
            ++Calls <= failures ? throw new InvalidOperationException("failed") : Task.CompletedTask;
    }
}
