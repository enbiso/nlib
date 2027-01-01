using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Enbiso.NLib.Idempotency;

namespace Enbiso.NLib.Cqrs.Idempotent
{
    /// <summary>
    /// Idempotent Command bus
    /// </summary>
    public interface IIdempotentCommandBus
    {
        Task<TResponse> Send<TResponse>(ICommand<TResponse> command, string requestId,
            CancellationToken cancellationToken = default(CancellationToken))
            where TResponse : ICommandResponse;
    }

    /// <inheritdoc />
    /// <summary>
    /// Idempotent Command bus implementation
    /// </summary>
    public class IdempotentCommandBus: IIdempotentCommandBus
    {
        private readonly ICommandBus _bus;
        private readonly IRequestManager _requestManager;

        public IdempotentCommandBus(ICommandBus bus, IRequestManager requestManager)
        {
            _bus = bus;
            _requestManager = requestManager;
        }

        public async Task<TResponse> Send<TResponse>(ICommand<TResponse> command, string requestId, CancellationToken cancellationToken = default(CancellationToken))            
            where TResponse : ICommandResponse
        {
            if (!Guid.TryParse(requestId, out var reqGuid))            
                throw new InvalidRequestIdException(requestId);

            if (command == null) throw new CommandValidationException("Request command is empty");

            var finished = await _requestManager.FindAsync(reqGuid);
            if (finished?.Response == null && !await _requestManager.TryStartAsync(reqGuid, command.GetType().Name))
            {
                // another call has it. It may have finished since the first look
                finished = await _requestManager.FindAsync(reqGuid);
                if (finished?.Response == null) throw new RequestInProgressException(requestId);
            }
            if (finished?.Response != null)
                return JsonSerializer.Deserialize<TResponse>(finished.Response);

            TResponse response;
            try
            {
                response = await _bus.Send(command, cancellationToken);
            }
            catch
            {
                try
                {
                    await _requestManager.CancelAsync(reqGuid);
                }
                catch
                {
                    // the command's own error matters more. The claim expires after InProgressTimeout
                }
                throw;
            }

            await _requestManager.CompleteAsync(reqGuid, JsonSerializer.Serialize(response));
            return response;
        }
    }

    /// <summary>
    /// The same request is being handled right now. Try again later to get its response.
    /// </summary>
    public class RequestInProgressException : Exception
    {
        public string RequestId { get; }
        public RequestInProgressException(string requestId) : base($"Request {requestId} is still in progress")
        {
            RequestId = requestId;
        }
    }

    /// <summary>
    /// Invalid request ID exception
    /// </summary>
    public class InvalidRequestIdException : Exception
    {
        public string RequestId { get; private set; }
        public InvalidRequestIdException(string requestId) : base($"Error parsing request ID")
        {
            RequestId = requestId;
        }
    }
}
