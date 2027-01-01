using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace Enbiso.NLib.Idempotency
{
    /// <inheritdoc />
    public class RequestManager : IRequestManager
    {
        private readonly IRequestLogRepo _repo;
        private readonly IdempotencyOptions _options;

        public RequestManager(IRequestLogRepo repo, IOptions<IdempotencyOptions> options)
        {
            _repo = repo;
            _options = options.Value;
        }

        public Task<RequestLog> FindAsync(Guid id) => _repo.FindAsync(id);

        public async Task<bool> TryStartAsync(Guid id, string name)
        {
            var now = DateTime.UtcNow;
            await _repo.RemoveUnfinishedAsync(id, now - _options.InProgressTimeout);
            return await _repo.TryAddAsync(new RequestLog { Id = id, Name = name, Time = now });
        }

        public Task CompleteAsync(Guid id, string response) =>
            _repo.SetResponseAsync(id, response ?? throw new ArgumentNullException(nameof(response)));

        public Task CancelAsync(Guid id) => 
            _repo.RemoveUnfinishedAsync(id, DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc));
    }

    /// <summary>
    /// Idempotency options
    /// </summary>
    public class IdempotencyOptions
    {
        /// <summary>
        /// A request without a response after this time counts as crashed, and can be sent again.
        /// Set it higher than your slowest request takes.
        /// </summary>
        public TimeSpan InProgressTimeout { get; set; } = TimeSpan.FromMinutes(10);
    }
}
