using System;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

namespace Enbiso.NLib.EventLogger.Mongo;

/// <summary>
/// The MongoDB 3.x driver can't write a Guid without an explicit representation
/// </summary>
internal static class EventLogClassMap
{
    public static void Register() => BsonClassMap.TryRegisterClassMap<EventLog>(map =>
    {
        map.AutoMap();
        map.MapMember(l => l.EventId).SetSerializer(new EventIdSerializer());
    });

    /// <summary>
    /// Writes the standard representation, and also reads the legacy one written by NLib 7 and earlier
    /// </summary>
    private class EventIdSerializer : StructSerializerBase<Guid>
    {
        public override void Serialize(BsonSerializationContext context, BsonSerializationArgs args, Guid value)
            => context.Writer.WriteBinaryData(new BsonBinaryData(value, GuidRepresentation.Standard));

        public override Guid Deserialize(BsonDeserializationContext context, BsonDeserializationArgs args)
        {
            var data = context.Reader.ReadBinaryData();
            return data.ToGuid(data.SubType == BsonBinarySubType.UuidLegacy
                ? GuidRepresentation.CSharpLegacy
                : GuidRepresentation.Standard);
        }
    }
}
