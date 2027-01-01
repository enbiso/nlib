using Duende.IdentityServer.Models;
using Duende.IdentityServer.Stores;
using Enbiso.NLib.EventLogger;
using Enbiso.NLib.EventLogger.Mongo;
using Enbiso.NLib.IdentityServer.Mongo.Models;
using Enbiso.NLib.IdentityServer.Mongo.Stores;
using MongoDB.Bson;
using MongoDB.Driver;
using Testcontainers.MongoDb;
using Xunit;

namespace Enbiso.NLib.Integration.Tests;

public class MongoTests : IAsyncLifetime
{
    private readonly MongoDbContainer _mongo = new MongoDbBuilder("mongo:8").Build();
    private IMongoClient _client;

    public async ValueTask InitializeAsync()
    {
        await _mongo.StartAsync();
        _client = new MongoClient(_mongo.GetConnectionString());
    }

    public async ValueTask DisposeAsync() => await _mongo.DisposeAsync();

    [Fact]
    public async Task Event_log_is_stored_and_updated()
    {
        var @event = new OrderPlaced { Customer = "Ada" };
        var service = new EventLoggerService(new MongoEventLogRepo(_client, "logs"));

        await service.SaveEventAsync(@event, "OrderPlaced", null);
        await service.MarkEventAsPublishedAsync(@event);

        var log = await new MongoEventLogRepo(_client, "logs").FindByIdAsync(@event.EventId);
        Assert.Equal(@event.EventId, log.EventId);
        Assert.Equal(EventState.Published, log.State);
        Assert.Equal(1, log.TimesSent);
        Assert.Equal("OrderPlaced", log.EventTypeName);
        Assert.Contains("Ada", log.Content);
    }

    [Fact]
    public async Task Event_log_reads_ids_written_in_the_legacy_format()
    {
        var id = Guid.NewGuid();
        await _client.GetDatabase("logs").GetCollection<BsonDocument>("eventLogs").InsertOneAsync(new BsonDocument
        {
            ["_id"] = id.ToString(),
            ["Log"] = new BsonDocument { ["EventId"] = new BsonBinaryData(id, GuidRepresentation.CSharpLegacy) }
        });

        Assert.Equal(id, (await new MongoEventLogRepo(_client, "logs").FindByIdAsync(id)).EventId);
    }

    [Fact]
    public async Task Grants_are_matched_on_the_given_values_only()
    {
        var store = await GrantStore();

        var all = await store.GetAllAsync(new PersistedGrantFilter { SubjectId = "ada" });
        var some = await store.GetAllAsync(new PersistedGrantFilter { SubjectId = "ada", ClientIds = ["web", "app"], Type = "refresh_token" });

        Assert.Equal(["1", "2", "3"], all.Select(g => g.Key).Order());
        Assert.Equal(["1"], some.Select(g => g.Key));
    }

    [Fact]
    public async Task Revoking_a_users_grants_removes_them_and_nothing_else()
    {
        var store = await GrantStore();

        await store.RemoveAllAsync(new PersistedGrantFilter { SubjectId = "ada", ClientId = "web" });

        Assert.Null(await store.GetAsync("1"));
        Assert.Null(await store.GetAsync("2"));
        Assert.NotNull(await store.GetAsync("3"));
        Assert.NotNull(await store.GetAsync("4"));
    }

    [Fact]
    public async Task An_empty_grant_filter_is_rejected()
    {
        var store = await GrantStore();

        await Assert.ThrowsAnyAsync<ArgumentException>(() => store.RemoveAllAsync(new PersistedGrantFilter()));
    }

    private async Task<MongoPersistedGrantStore> GrantStore()
    {
        var store = new MongoPersistedGrantStore(
            _client.GetDatabase("identity").GetCollection<PersistedGrantData>(Guid.NewGuid().ToString()));
        await store.StoreAsync(Grant("1", "ada", "web", "refresh_token"));
        await store.StoreAsync(Grant("1", "ada", "web", "refresh_token"));
        await store.StoreAsync(Grant("2", "ada", "web", "user_consent"));
        await store.StoreAsync(Grant("3", "ada", "other", "refresh_token"));
        await store.StoreAsync(Grant("4", "grace", "web", "refresh_token"));
        return store;
    }

    private static PersistedGrant Grant(string key, string subject, string client, string type) =>
        new() { Key = key, SubjectId = subject, ClientId = client, Type = type, SessionId = "s", Data = "{}" };
}
