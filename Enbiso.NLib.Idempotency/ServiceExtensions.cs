using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Enbiso.NLib.Idempotency
{
    public static class ServiceExtensions
    {
        public static void AddIdempotency(this IServiceCollection services)
        {
            services.AddOptions();
            services.TryAddTransient<IRequestManager, RequestManager>();
        }

        public static void AddIdempotency(this IServiceCollection services, Action<IdempotencyOptions> options)
        {
            services.AddIdempotency();
            services.Configure(options);
        }
    }
}
