using System;
using System.Threading.Tasks;

namespace Enbiso.NLib.Idempotency
{
    public interface IRequestManager
    {
        /// <summary>
        /// Find a request
        /// </summary>
        Task<RequestLog> FindAsync(Guid id);

        /// <summary>
        /// Claim a request before doing its work
        /// </summary>
        /// <returns>False if the request is already in progress or finished</returns>
        Task<bool> TryStartAsync(Guid id, string name);

        /// <summary>
        /// Store the response of a claimed request
        /// </summary>
        Task CompleteAsync(Guid id, string response);

        /// <summary>
        /// Release a claimed request that failed, so it can be sent again
        /// </summary>
        Task CancelAsync(Guid id);
    }
}
