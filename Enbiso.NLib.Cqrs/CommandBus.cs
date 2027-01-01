using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Enbiso.NLib.Cqrs
{
    public interface ICommandBus
    {
        Task<TResponse> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default)
            where TResponse : ICommandResponse;
    }

    public class CommandBus : ICommandBus
    {
        private static readonly ConcurrentDictionary<(Type Command, Type Response), object> Dispatchers = new();
        private readonly IServiceProvider _services;

        public CommandBus(IServiceProvider services)
        {
            _services = services;
        }

        public Task<TResponse> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default)
            where TResponse : ICommandResponse
        {
            if (command == null) throw new CommandValidationException("Request command is empty");

            var dispatcher = (Dispatcher<TResponse>)Dispatchers.GetOrAdd((command.GetType(), typeof(TResponse)),
                key => Activator.CreateInstance(typeof(Dispatcher<,>).MakeGenericType(key.Command, key.Response)));
            return dispatcher.Send(command, _services, cancellationToken);
        }

        private abstract class Dispatcher<TResponse> where TResponse : ICommandResponse
        {
            public abstract Task<TResponse> Send(ICommand<TResponse> command, IServiceProvider services,
                CancellationToken cancellationToken);
        }

        // knows the command type, so handlers and behaviors can be called without reflection
        private class Dispatcher<TCommand, TResponse> : Dispatcher<TResponse>
            where TCommand : ICommand<TResponse>
            where TResponse : ICommandResponse
        {
            public override Task<TResponse> Send(ICommand<TResponse> command, IServiceProvider services,
                CancellationToken cancellationToken)
            {
                var request = (TCommand)command;
                CommandHandlerDelegate<TResponse> handle = () =>
                    services.GetRequiredService<ICommandHandler<TCommand, TResponse>>().Handle(request, cancellationToken);

                return services.GetServices<ICommandBehavior<TCommand, TResponse>>().Reverse()
                    .Aggregate(handle, (next, behavior) => () => behavior.Handle(request, next, cancellationToken))();
            }
        }
    }
}
