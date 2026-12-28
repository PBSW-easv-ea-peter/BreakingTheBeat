using MongoDB.Bson;
using MongoDB.Driver;
using MusicQualityControl.Domain.Reviews;
using MusicQualityControl.Features.Reviews;

namespace MusicQualityControl.Infrastructure.Mongo;

public class MongoReleaseReviewRepository : IReleaseReviewRepository
{
    public const string CollectionName = "releases";

    private static readonly FilterDefinitionBuilder<ReleaseReview> Filter = Builders<ReleaseReview>.Filter;
    private static readonly UpdateDefinitionBuilder<ReleaseReview> Update = Builders<ReleaseReview>.Update;

    private readonly IMongoCollection<ReleaseReview> _releases;

    public MongoReleaseReviewRepository(IMongoDatabase database)
    {
        _releases = database.GetCollection<ReleaseReview>(CollectionName);
    }

    public async Task<ReleaseReview?> GetAsync(Guid releaseId, CancellationToken cancellationToken)
    {
        return await _releases.Find(Filter.Eq(r => r.Id, releaseId)).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<List<ReleaseReview>> GetQueueAsync(ReleaseReviewStatus? status, CancellationToken cancellationToken)
    {
        var filter = status is null ? Filter.Empty : Filter.Eq(r => r.Status, status.Value);

        // Display fields come from the latest entry of each property ($slice: -1, decision 6).
        var projection = Builders<ReleaseReview>.Projection.Exclude(r => r.Outbox);
        foreach (var property in ReleaseProperties.All)
            projection = projection.Slice($"properties.{property}", -1);

        return await _releases.Find(filter)
            .Project<ReleaseReview>(projection)
            .SortBy(r => r.SubmittedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> InsertAsync(ReleaseReview review, CancellationToken cancellationToken)
    {
        try
        {
            await _releases.InsertOneAsync(review, cancellationToken: cancellationToken);
            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // Two deliveries of the first event: the other one created it already.
            return false;
        }
    }

    public async Task<bool> AddSubmissionAsync(Guid releaseId, int revision, ReleaseReviewStatus status, DateTime submittedAt,
        IReadOnlyDictionary<string, PropertyEntry> entries, CancellationToken cancellationToken)
    {
        var filter = Filter.Eq(r => r.Id, releaseId) & Filter.Lt(r => r.CurrentRevision, revision);

        var updates = new List<UpdateDefinition<ReleaseReview>>
        {
            Update.Set(r => r.CurrentRevision, revision),
            Update.Set(r => r.Status, status),
            Update.Set(r => r.SubmittedAt, submittedAt),
            // Back in the queue. The withdrawn entries keep their own withdrawnAt (append-only, #10).
            Update.Set(r => r.WithdrawnAt, null)
        };
        foreach (var (property, entry) in entries)
            updates.Add(Update.Push($"properties.{property}", entry));

        var result = await _releases.UpdateOneAsync(filter, Update.Combine(updates), cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

    public async Task<bool> ApplyReviewAsync(Guid releaseId, int revision, IReadOnlyDictionary<string, PropertyDecision> decisions,
        ReviewOutcome outcome, DateTime reviewedAt, CancellationToken cancellationToken)
    {
        // The filter repeats the checks from ReleaseReviewRules.Decide, so a review that loses a
        // race (decided or resubmitted after we read the document) changes nothing.
        var filter = Filter.Eq(r => r.Id, releaseId)
            & Filter.Eq(r => r.CurrentRevision, revision)
            & Filter.In(r => r.Status, [ReleaseReviewStatus.AwaitingQc, ReleaseReviewStatus.ReadyForRecheck]);

        var updates = new List<UpdateDefinition<ReleaseReview>>();
        foreach (var (property, decision) in decisions)
        {
            // $[p] = the pending entry. A reviewed entry can never be overwritten (decision 3).
            updates.Add(Update.Set($"properties.{property}.$[p].reviewedAt", reviewedAt));
            updates.Add(Update.Set($"properties.{property}.$[p].approved", decision.Approved));
            if (!string.IsNullOrWhiteSpace(decision.Comment))
                updates.Add(Update.Set($"properties.{property}.$[p].comment", decision.Comment));
        }

        updates.Add(Update.Set(r => r.Status, outcome.Status));
        if (outcome.Status == ReleaseReviewStatus.Approved)
            updates.Add(Update.Set(r => r.ApprovedRevision, revision));
        if (outcome.LatestNote is not null)
            updates.Add(Update.Set(r => r.LatestNote, outcome.LatestNote));

        // Same updateOne as the status: no decision without its return event (decision 5).
        updates.Add(Update.Push(r => r.Outbox, outcome.OutboxEntry));

        // MongoDB rejects an array filter that no update path uses. There are no decisions when every
        // property was approved earlier, e.g. withdrawn after approval and resubmitted unchanged.
        UpdateOptions options = new();
        if (decisions.Count > 0)
            options.ArrayFilters = [new BsonDocumentArrayFilterDefinition<BsonDocument>(PendingEntry)];

        var result = await _releases.UpdateOneAsync(filter, Update.Combine(updates), options, cancellationToken);
        return result.ModifiedCount == 1;
    }

    // An entry waiting for review: not reviewed and not closed by a withdrawal. null also matches a missing field.
    private static readonly BsonDocument PendingEntry = new()
    {
        { "p.reviewedAt", BsonNull.Value },
        { "p.withdrawnAt", BsonNull.Value }
    };

    public async Task<bool> WithdrawAsync(Guid releaseId, DateTime withdrawnAt, CancellationToken cancellationToken)
    {
        // Pending return events stay in the outbox: MusicCatalog acks and ignores a decision for a
        // release that no longer waits for QC (ADR 0004).
        FilterDefinition<ReleaseReview> filter = Filter.Eq(r => r.Id, releaseId)
            & Filter.Ne(r => r.Status, ReleaseReviewStatus.Withdrawn);
        List<UpdateDefinition<ReleaseReview>> updates =
        [
            Update.Set(r => r.Status, ReleaseReviewStatus.Withdrawn),
            Update.Set(r => r.WithdrawnAt, withdrawnAt)
        ];

        // Close the entries that were still pending, so a resubmission gets new ones (decision 3).
        // Every document has all ReleaseProperties.All (NewReview), so the array paths exist.
        foreach (string property in ReleaseProperties.All)
            updates.Add(Update.Set($"properties.{property}.$[p].withdrawnAt", withdrawnAt));

        UpdateOptions options = new()
        {
            ArrayFilters = [new BsonDocumentArrayFilterDefinition<BsonDocument>(PendingEntry)]
        };

        UpdateResult result = await _releases.UpdateOneAsync(filter, Update.Combine(updates), options, cancellationToken);
        return result.ModifiedCount == 1;
    }

    public async Task<List<ReleaseReview>> GetWithPendingOutboxAsync(int limit, CancellationToken cancellationToken)
    {
        // Same filter as the partial index, otherwise MongoDB cannot use it.
        var filter = new BsonDocument("outbox.eventId", new BsonDocument("$exists", true));
        var projection = Builders<ReleaseReview>.Projection.Include(r => r.Id).Include(r => r.Outbox);

        return await _releases.Find(filter)
            .Project<ReleaseReview>(projection)
            .Limit(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task RemoveOutboxEntryAsync(Guid releaseId, Guid eventId, CancellationToken cancellationToken)
    {
        await _releases.UpdateOneAsync(
            Filter.Eq(r => r.Id, releaseId),
            Update.PullFilter(r => r.Outbox, e => e.EventId == eventId),
            cancellationToken: cancellationToken);
    }
}
