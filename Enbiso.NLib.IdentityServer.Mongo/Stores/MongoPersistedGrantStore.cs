using Duende.IdentityServer.Extensions;
using Duende.IdentityServer.Models;
using Duende.IdentityServer.Stores;
using Enbiso.NLib.IdentityServer.Mongo.Models;
using MongoDB.Driver;

namespace Enbiso.NLib.IdentityServer.Mongo.Stores
{
    public class MongoPersistedGrantStore: IPersistedGrantStore
    {

        private readonly IMongoCollection<PersistedGrantData> _persistedGrants;

        public MongoPersistedGrantStore(IMongoCollection<PersistedGrantData> persistedGrants)
        {
            _persistedGrants = persistedGrants;
        }

        public Task StoreAsync(PersistedGrant grant) =>
            _persistedGrants.ReplaceOneAsync(g => g.Id == grant.Key, new PersistedGrantData
            {
                Id = grant.Key,
                PersistedGrant = grant
            }, new ReplaceOptions { IsUpsert = true });

        public Task<PersistedGrant> GetAsync(string key) => _persistedGrants.Find(p => p.Id == key)
            .Project(p => p.PersistedGrant).FirstOrDefaultAsync();

        public async Task<IEnumerable<PersistedGrant>> GetAllAsync(PersistedGrantFilter filter) =>
            await _persistedGrants.Find(ToMongoFilter(filter)).Project(p => p.PersistedGrant).ToListAsync();

        public Task RemoveAsync(string key) => _persistedGrants.DeleteOneAsync(w => w.Id == key);

        public Task RemoveAllAsync(PersistedGrantFilter filter) =>
            _persistedGrants.DeleteManyAsync(ToMongoFilter(filter));

        /// <summary>
        /// Match only on the values that are set, like the Duende stores do
        /// </summary>
        private static FilterDefinition<PersistedGrantData> ToMongoFilter(PersistedGrantFilter filter)
        {
            // throws when nothing is set, which would otherwise match every grant
            filter.Validate();

            var builder = Builders<PersistedGrantData>.Filter;
            var result = builder.Empty;

            if (!string.IsNullOrWhiteSpace(filter.SubjectId))
                result &= builder.Eq(p => p.PersistedGrant.SubjectId, filter.SubjectId);
            if (!string.IsNullOrWhiteSpace(filter.SessionId))
                result &= builder.Eq(p => p.PersistedGrant.SessionId, filter.SessionId);

            var clientIds = Combine(filter.ClientId, filter.ClientIds);
            if (clientIds.Count > 0)
                result &= builder.In(p => p.PersistedGrant.ClientId, clientIds);

            var types = Combine(filter.Type, filter.Types);
            if (types.Count > 0)
                result &= builder.In(p => p.PersistedGrant.Type, types);

            return result;
        }

        private static List<string> Combine(string single, IEnumerable<string> many)
        {
            var values = new List<string>(many ?? []);
            if (!string.IsNullOrWhiteSpace(single)) values.Add(single);
            return values;
        }
    }
}
