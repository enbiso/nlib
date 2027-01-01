using Enbiso.NLib.Cqrs;
using Enbiso.NLib.Domain;
using Enbiso.NLib.Domain.Events;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Enbiso.NLib.Unit.Tests;

public class DomainEventTests
{
    private readonly List<string> _log = [];

    [Fact]
    public async Task Runs_all_handlers_of_the_event_and_its_base_types()
    {
        IDomainEvent @event = new Renamed();

        await Bus().Publish(@event);

        Assert.Equal(["first", "second", "any"], _log.Order(Comparer<string>.Create((a, b) => Rank(a) - Rank(b))));
        Assert.Equal("any", _log.Last());
    }

    [Fact]
    public async Task Publishes_the_events_of_entities()
    {
        var customer = new Customer();
        customer.AddEvent(new Renamed());

        await Task.WhenAll(Bus().PublishFromEntities([customer]));

        Assert.Equal(3, _log.Count);
    }

    [Fact]
    public async Task Handlers_are_registered_when_cqrs_was_added_with_another_assembly()
    {
        var services = new ServiceCollection().AddLogging().AddSingleton(_log);
        services.AddCqrs(typeof(string).Assembly);
        services.AddDomainEvents(typeof(DomainEventTests).Assembly);

        await services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IDomainEventBus>()
            .Publish(new Renamed());

        Assert.Equal(3, _log.Count);
    }

    private static int Rank(string name) => name switch { "first" => 0, "second" => 1, _ => 2 };

    private IDomainEventBus Bus() => new ServiceCollection().AddSingleton(_log).AddDomainEvents()
        .BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IDomainEventBus>();

    private class Customer : Entity<int>;

    public class Renamed : IDomainEvent;

    public class First(List<string> log) : IDomainEventHandler<Renamed>
    {
        public Task Handle(Renamed notification, CancellationToken cancellationToken)
        {
            log.Add("first");
            return Task.CompletedTask;
        }
    }

    public class Second(List<string> log) : IDomainEventHandler<Renamed>
    {
        public Task Handle(Renamed notification, CancellationToken cancellationToken)
        {
            log.Add("second");
            return Task.CompletedTask;
        }
    }

    public class Any(List<string> log) : IDomainEventHandler<IDomainEvent>
    {
        public Task Handle(IDomainEvent notification, CancellationToken cancellationToken)
        {
            log.Add("any");
            return Task.CompletedTask;
        }
    }
}
