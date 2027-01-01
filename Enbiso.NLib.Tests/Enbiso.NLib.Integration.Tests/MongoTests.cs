using Enbiso.NLib.EventLogger;
using Enbiso.NLib.EventLogger.Mongo;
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
}
