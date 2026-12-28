using MongoDB.Bson;
using MongoDB.Driver;

namespace DbdExperiment;

// Same document shape and updates as MongoReleaseReviewRepository in QualityService (#37).
public sealed class MongoStore(IMongoDatabase database)
{
    private readonly IMongoCollection<BsonDocument> _releases = database.GetCollection<BsonDocument>("releases");

    private static readonly BsonDocument QueueFilter = new("status", Statuses.AwaitingQc);
    private static readonly BsonDocument QueueSort = new("submittedAt", 1);
    private static readonly BsonDocument QueueProjection = new()
    {
        { "outbox", 0 },
        { "properties.title", new BsonDocument("$slice", -1) },
        { "properties.version", new BsonDocument("$slice", -1) },
        { "properties.ean", new BsonDocument("$slice", -1) }
    };

    private static readonly BsonDocument[] RejectionsPipeline =
    [
        new("$project", new BsonDocument("p", new BsonDocument("$objectToArray", "$properties"))),
        new("$unwind", "$p"),
        new("$unwind", "$p.v"),
        new("$match", new BsonDocument("p.v.approved", false)),
        new("$group", new BsonDocument { { "_id", "$p.k" }, { "count", new BsonDocument("$sum", 1) } }),
        new("$sort", new BsonDocument("count", -1))
    ];

    public async Task LoadAsync(List<Release> releases)
    {
        await database.DropCollectionAsync("releases");
        foreach (Release[] chunk in releases.Chunk(5000))
        {
            await _releases.InsertManyAsync(chunk.Select(ToDocument));
        }
    }

    public Task CreateQueueIndexAsync() => _releases.Indexes.CreateOneAsync(
        new CreateIndexModel<BsonDocument>(new BsonDocument { { "status", 1 }, { "submittedAt", 1 } }));

    public async Task<int> QueueAsync() =>
        (await _releases.Find(QueueFilter).Project(QueueProjection).Sort(QueueSort).Limit(20).ToListAsync()).Count;

    public async Task<string> QueueIdsAsync() => string.Join(" ",
        (await _releases.Find(QueueFilter).Sort(QueueSort).Limit(20).ToListAsync()).Select(d => d["_id"].AsGuid));

    public async Task<int> HistoryAsync(Guid id)
    {
        BsonDocument document = await _releases.Find(ById(id)).SingleAsync();
        return document["properties"].AsBsonDocument.Values.Sum(v => v.AsBsonArray.Count);
    }

    public async Task<List<BsonDocument>> RejectionsAsync() =>
        await (await _releases.AggregateAsync<BsonDocument>(RejectionsPipeline)).ToListAsync();

    public Task<BsonDocument> ExplainQueueAsync() => ExplainAsync(new BsonDocument
    {
        { "find", "releases" }, { "filter", QueueFilter }, { "projection", QueueProjection }, { "sort", QueueSort }, { "limit", 20 }
    });

    public Task<BsonDocument> ExplainHistoryAsync(Guid id) => ExplainAsync(new BsonDocument { { "find", "releases" }, { "filter", ById(id) } });

    public Task<BsonDocument> ExplainRejectionsAsync() => ExplainAsync(new BsonDocument
    {
        { "aggregate", "releases" }, { "pipeline", new BsonArray(RejectionsPipeline) }, { "cursor", new BsonDocument() }
    });

    private Task<BsonDocument> ExplainAsync(BsonDocument command) => database.RunCommandAsync<BsonDocument>(
        new BsonDocument { { "explain", command }, { "verbosity", "executionStats" } });

    // One updateOne: decision, status and return event together.
    public async Task<bool> ReviewAsync(Release release, bool approve)
    {
        BsonDocument set = EntrySet(release, approve);
        set.AddRange(StatusSet(release, approve));
        BsonDocument update = new() { { "$set", set }, { "$push", OutboxPush(release, approve) } };
        UpdateResult result = await _releases.UpdateOneAsync(PendingFilter(release), update, PendingEntries());
        return result.ModifiedCount == 1;
    }

    // Experiment 3, one write: the $push at the end is invalid, so the server fails during the update.
    public async Task FailingReviewSingleAsync(Release release)
    {
        BsonDocument set = EntrySet(release, approve: true);
        set.AddRange(StatusSet(release, approve: true));
        BsonDocument update = new() { { "$set", set }, { "$push", new BsonDocument("submittedAt", "not an array") } };
        try
        {
            await _releases.UpdateOneAsync(PendingFilter(release), update, PendingEntries());
        }
        catch (MongoWriteException exception)
        {
            throw new SimulatedCrashException(exception.WriteError.Message);
        }
    }

    // Experiment 3, two writes: the client fails between the entries and the status.
    public async Task FailingReviewSplitAsync(Release release)
    {
        await _releases.UpdateOneAsync(PendingFilter(release), new BsonDocument("$set", EntrySet(release, approve: true)), PendingEntries());
        throw new SimulatedCrashException();
    }

    public async Task<ReviewState> GetStateAsync(Guid id)
    {
        BsonDocument document = await _releases.Find(ById(id)).SingleAsync();
        int revision = document["currentRevision"].AsInt32;
        List<BsonDocument> entries = document["properties"].AsBsonDocument.Values.SelectMany(v => v.AsBsonArray).Select(e => e.AsBsonDocument).ToList();
        return new ReviewState(
            document["status"].AsString,
            entries.Count(e => e["reviewedAt"].IsBsonNull && e["withdrawnAt"].IsBsonNull),
            entries.Count(e => e["revision"].AsInt32 == revision && e["approved"] == false),
            document["outbox"].AsBsonArray.Count);
    }

    private static BsonDocument ById(Guid id) => new("_id", new BsonBinaryData(id, GuidRepresentation.Standard));

    private static BsonDocument PendingFilter(Release release)
    {
        BsonDocument filter = ById(release.Id);
        filter.Add("currentRevision", release.CurrentRevision);
        filter.Add("status", new BsonDocument("$in", new BsonArray { Statuses.AwaitingQc, Statuses.ReadyForRecheck }));
        return filter;
    }

    private static UpdateOptions PendingEntries() => new()
    {
        ArrayFilters = [new BsonDocumentArrayFilterDefinition<BsonDocument>(new BsonDocument { { "p.reviewedAt", BsonNull.Value }, { "p.withdrawnAt", BsonNull.Value } })]
    };

    private static BsonDocument EntrySet(Release release, bool approve)
    {
        BsonDocument set = [];
        foreach (Entry entry in release.Entries.Where(e => e.ReviewedAt is null && e.WithdrawnAt is null))
        {
            set.Add($"properties.{entry.Property}.$[p].reviewedAt", DateTime.UtcNow);
            set.Add($"properties.{entry.Property}.$[p].approved", approve);
            if (!approve)
            {
                set.Add($"properties.{entry.Property}.$[p].comment", PostgresStore.ReviewComment);
            }
        }

        return set;
    }

    private static BsonDocument StatusSet(Release release, bool approve) => approve
        ? new BsonDocument { { "status", Statuses.Approved }, { "approvedRevision", release.CurrentRevision } }
        : new BsonDocument
        {
            { "status", Statuses.ReturnedForFixes },
            { "latestNote", new BsonDocument { { "comment", PostgresStore.ReviewComment }, { "at", DateTime.UtcNow } } }
        };

    private static BsonDocument OutboxPush(Release release, bool approve) => new("outbox", new BsonDocument
    {
        { "eventId", new BsonBinaryData(Guid.NewGuid(), GuidRepresentation.Standard) },
        { "type", approve ? "ReleaseApproved" : "ReleaseReturnedForFixes" },
        { "revision", release.CurrentRevision },
        { "at", DateTime.UtcNow }
    });

    private static BsonDocument ToDocument(Release r)
    {
        BsonDocument properties = [];
        foreach (string property in DataGenerator.Properties)
        {
            properties.Add(property, new BsonArray(r.Entries.Where(e => e.Property == property).Select(e => new BsonDocument
            {
                { "content", e.Content }, { "revision", e.Revision }, { "reviewedAt", Value(e.ReviewedAt) },
                { "approved", Value(e.Approved) }, { "comment", Value(e.Comment) }, { "withdrawnAt", Value(e.WithdrawnAt) }
            })));
        }

        return new BsonDocument
        {
            { "_id", new BsonBinaryData(r.Id, GuidRepresentation.Standard) },
            { "submittedAt", r.SubmittedAt },
            { "currentRevision", r.CurrentRevision },
            { "approvedRevision", Value(r.ApprovedRevision) },
            { "status", r.Status },
            { "latestNote", r.LatestComment is null ? BsonNull.Value : new BsonDocument { { "comment", r.LatestComment }, { "at", Value(r.LatestCommentAt) } } },
            { "withdrawnAt", Value(r.WithdrawnAt) },
            { "properties", properties },
            { "outbox", new BsonArray() }
        };
    }

    private static BsonValue Value(object? value) => value is null ? BsonNull.Value : BsonValue.Create(value);
}
