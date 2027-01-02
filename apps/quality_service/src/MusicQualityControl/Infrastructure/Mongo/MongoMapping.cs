using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using MusicQualityControl.Domain.Reviews;

namespace MusicQualityControl.Infrastructure.Mongo;

public static class MongoMapping
{
    private static int _registered;

    // camelCase fields and enums as strings, as in docs/QC_dokumentmodel.md. Only for the review
    // types, so nothing else in the process is affected.
    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1)
            return;

        // MongoDB.Driver 3.x needs an explicit Guid representation (decision 4).
        try
        {
            BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        }
        catch (BsonSerializationException)
        {
            // Already registered elsewhere.
        }

        var pack = new ConventionPack
        {
            new CamelCaseElementNameConvention(),
            new EnumRepresentationConvention(BsonType.String),
            new IgnoreExtraElementsConvention(true)
        };
        ConventionRegistry.Register(
            "QcReviews",
            pack,
            t => t.Namespace == typeof(ReleaseReview).Namespace);
    }

    // Decision 7. createIndex is idempotent, so this runs at every start-up.
    public static async Task EnsureIndexesAsync(IMongoDatabase database, CancellationToken cancellationToken = default)
    {
        var releases = database.GetCollection<BsonDocument>(MongoReleaseReviewRepository.CollectionName);

        await releases.Indexes.CreateManyAsync(
        [
            // A1: equality on status, sort on submittedAt (ESR).
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("status").Ascending("submittedAt")),

            // Outbox: only documents with pending events are in the index.
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("outbox.eventId"),
                new CreateIndexOptions<BsonDocument>
                {
                    PartialFilterExpression = new BsonDocument("outbox.eventId", new BsonDocument("$exists", true))
                })
        ], cancellationToken);
    }
}
