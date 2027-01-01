using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Enbiso.NLib.Idempotency.EntityFramework
{
    /// <summary>
    /// Request log in the application's database. Apart from adding a request, it doesn't touch the change tracker,
    /// so it never saves what a failed command left behind.
    /// </summary>
    public class RequestLogRepo<TDbContext>: IRequestLogRepo where TDbContext: DbContext
    {
        private readonly TDbContext _context;

        public RequestLogRepo(TDbContext context)
        {
            _context = context;
        }

        public Task<RequestLog> FindAsync(Guid id) =>
            _context.Set<RequestLog>().AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);

        public async Task<bool> TryAddAsync(RequestLog requestLog)
        {
            var entry = _context.Set<RequestLog>().Add(requestLog);
            try
            {
                await _context.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateException)
            {
                entry.State = EntityState.Detached;
                if (await FindAsync(requestLog.Id) == null) throw;
                return false;
            }
            finally
            {
                entry.State = EntityState.Detached;
            }
        }

        public Task SetResponseAsync(Guid id, string response) =>
            _context.Set<RequestLog>().Where(r => r.Id == id)
                .ExecuteUpdateAsync(set => set.SetProperty(r => r.Response, response));

        public Task RemoveUnfinishedAsync(Guid id, DateTime startedBefore) =>
            _context.Set<RequestLog>().Where(r => r.Id == id && r.Response == null && r.Time < startedBefore)
                .ExecuteDeleteAsync();
    }
}
