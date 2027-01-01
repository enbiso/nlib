using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Enbiso.NLib.EventBus
{
    public static class ServiceExtensions
    {
        /// <summary>
        /// Add the event bus core. The broker packages call this themselves, and calling it again changes nothing.
        /// </summary>
        /// <param name="services"></param>
        public static void AddEventBus(this IServiceCollection services)
        {
            services.AddOptions();
            services.TryAddSingleton<IEventProcessor, EventProcessor>();
            services.TryAddSingleton<IEventService, EventService>();
            services.TryAddSingleton<IEventTypeManager, EventTypeManager>();
            services.TryAddTransient<IEventSubscriptionService, EventSubscriptionService>();
        }

        /// <summary>
        /// Add the event bus core and set the event processing options
        /// </summary>
        /// <param name="services"></param>
        /// <param name="options"></param>
        public static void AddEventBus(this IServiceCollection services, Action<EventBusOptions> options)
        {
            services.AddEventBus();
            services.Configure(options);
        }
    }
}
