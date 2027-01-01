using System.Linq;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Enbiso.NLib.Domain.Events
{
    public static class ServiceExtensions
    {
        /// <summary>
        /// Add the domain event bus, and the domain event handlers of the calling assembly
        /// </summary>
        public static IServiceCollection AddDomainEvents(this IServiceCollection services)
        {
            return services.AddDomainEvents(Assembly.GetCallingAssembly());
        }

        /// <summary>
        /// Add the domain event bus, and the domain event handlers of the given assemblies.
        /// Can be called more than once, for example by each module of an application.
        /// </summary>
        public static IServiceCollection AddDomainEvents(this IServiceCollection services, params Assembly[] assemblies)
        {
            services.TryAddScoped<IDomainEventBus, DomainEventBus>();

            foreach (var type in assemblies.Distinct().SelectMany(a => a.DefinedTypes)
                         .Where(t => t is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false }))
            foreach (var handler in type.ImplementedInterfaces.Where(i =>
                         i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>)))
                services.TryAddEnumerable(ServiceDescriptor.Transient(handler, type));

            return services;
        }
    }
}
