using System;
using System.Threading.Tasks;

namespace Enbiso.NLib.Idempotency
{
    /// <summary>
    /// Request log storage. The ID must be unique, and every method saves straight away.
    /// </summary>
    public interface IRequestLogRepo
    {
        Task<RequestLog> FindAsync(Guid id);

        /// <summary>
        /// Add a request
        /// </summary>
        /// <returns>False if the ID already exists</returns>
        Task<bool> TryAddAsync(RequestLog requestLog);

        /// <summary>
        /// Store the response of a request
        /// </summary>
        Task SetResponseAsync(Guid id, string response);

        /// <summary>
        /// Remove a request that has no response and started before the given time (UTC)
        /// </summary>
        Task RemoveUnfinishedAsync(Guid id, DateTime startedBefore);
    }
}
