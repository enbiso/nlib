using System.Threading;
using System.Threading.Tasks;

namespace Enbiso.NLib.Cqrs
{
    public interface IBaseCommand
    {
    }

    public interface ICommand<out TResponse>: IBaseCommand where TResponse: ICommandResponse
    {
    }

    public interface ICommandResponse
    {
    }

    /// <summary>
    /// Handles a command. Each command has one handler.
    /// </summary>
    public interface ICommandHandler<in TCommand, TResponse>
        where TCommand : ICommand<TResponse>
        where TResponse: ICommandResponse
    {
        Task<TResponse> Handle(TCommand request, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Calls the next behavior, or the command handler
    /// </summary>
    public delegate Task<TResponse> CommandHandlerDelegate<TResponse>();

    /// <summary>
    /// Wraps the handling of commands. Behaviors run in the order they are registered, and the first one is the outermost.
    /// </summary>
    public interface ICommandBehavior<in TCommand, TResponse>
        where TCommand : ICommand<TResponse>
        where TResponse : ICommandResponse
    {
        Task<TResponse> Handle(TCommand request, CommandHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
    }

    public interface ICommandPreProcessor<in TCommand, TResponse>
        where TCommand : ICommand<TResponse>
        where TResponse: ICommandResponse
    {
        Task Process(TCommand request, CancellationToken cancellationToken);
    }

    public interface ICommandPostProcessor<in TCommand, in TResponse>
        where TCommand : ICommand<TResponse>
        where TResponse : ICommandResponse
    {
        Task Process(TCommand request, TResponse response, CancellationToken cancellationToken);
    }
}
