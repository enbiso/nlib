using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Enbiso.NLib.Domain.Events
{
    /// <summary>
    /// Domain event bus
    /// </summary>
    public interface IDomainEventBus
    {
        /// <summary>
        /// Run the handlers of an event one after the other. Stops at the first one that fails.
        /// </summary>
        Task Publish<TDomainEvent>(TDomainEvent @event, CancellationToken cancellationToken = default) where TDomainEvent : IDomainEvent;
        Task[] PublishFromEntities(IEnumerable<IEntity> entities, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Domain event bus implementation
    /// </summary>
    public class DomainEventBus: IDomainEventBus
    {
        private static readonly ConcurrentDictionary<Type, Dispatcher[]> Dispatchers = new();
        private readonly IServiceProvider _services;

        public DomainEventBus(IServiceProvider services)
        {
            _services = services;
        }

        public async Task Publish<TDomainEvent>(TDomainEvent @event, CancellationToken cancellationToken = default) where TDomainEvent : IDomainEvent
        {
            ArgumentNullException.ThrowIfNull(@event);

            foreach (var dispatcher in Dispatchers.GetOrAdd(@event.GetType(), CreateDispatchers))
                await dispatcher.Publish(@event, _services, cancellationToken);
        }

        public Task[] PublishFromEntities(IEnumerable<IEntity> entities, CancellationToken cancellationToken = default)
        {
            return entities.GetEvents<IDomainEvent>().Select(e => Publish(e, cancellationToken)).ToArray();
        }

        /// <summary>
        /// One dispatcher for the event itself, then for each base class and interface that is a domain event
        /// </summary>
        private static Dispatcher[] CreateDispatchers(Type eventType)
        {
            var types = new List<Type>();
            for (var type = eventType; type != null; type = type.BaseType) types.Add(type);
            types.AddRange(eventType.GetInterfaces());

            return types.Where(t => typeof(IDomainEvent).IsAssignableFrom(t))
                .Select(t => (Dispatcher)Activator.CreateInstance(typeof(Dispatcher<>).MakeGenericType(t)))
                .ToArray();
        }

        private abstract class Dispatcher
        {
            public abstract Task Publish(IDomainEvent @event, IServiceProvider services, CancellationToken cancellationToken);
        }

        private class Dispatcher<TDomainEvent> : Dispatcher where TDomainEvent : IDomainEvent
        {
            public override async Task Publish(IDomainEvent @event, IServiceProvider services, CancellationToken cancellationToken)
            {
                foreach (var handler in services.GetServices<IDomainEventHandler<TDomainEvent>>())
                    await handler.Handle((TDomainEvent)@event, cancellationToken);
            }
        }
    }
}
