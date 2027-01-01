using System;
using System.Linq;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Enbiso.NLib.Cqrs
{
    public static class ServiceExtensions
    {
        /// <summary>
        /// Add the command bus
        /// </summary>
        /// <param name="services"></param>
        /// <param name="autoLoadHandlers">Register the command handlers of the calling assembly</param>
        public static IServiceCollection AddCqrs(this IServiceCollection services, bool autoLoadHandlers = true)
        {
            if (!autoLoadHandlers) return services.AddCqrs(Array.Empty<Assembly>());
            return services.AddCqrs(Assembly.GetCallingAssembly());
        }

        /// <summary>
        /// Add the command bus, and the command handlers of the given assemblies.
        /// Can be called more than once, for example by each module of an application.
        /// </summary>
        /// <param name="services"></param>
        /// <param name="assemblies"></param>
        public static IServiceCollection AddCqrs(this IServiceCollection services, params Assembly[] assemblies)
        {
            services.TryAddScoped<ICommandBus, CommandBus>();
            services.TryAddEnumerable(new[]
            {
                ServiceDescriptor.Transient(typeof(ICommandBehavior<,>), typeof(LoggingBehavior<,>)),
                ServiceDescriptor.Transient(typeof(ICommandBehavior<,>), typeof(ValidatorBehavior<,>)),
                ServiceDescriptor.Transient(typeof(ICommandBehavior<,>), typeof(ProcessorBehaviour<,>))
            });

            foreach (var type in assemblies.Distinct().SelectMany(a => a.DefinedTypes)
                         .Where(t => t is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false }))
            foreach (var handler in type.ImplementedInterfaces.Where(i =>
                         i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICommandHandler<,>)))
                services.TryAddTransient(handler, type);

            return services;
        }
    }
}
