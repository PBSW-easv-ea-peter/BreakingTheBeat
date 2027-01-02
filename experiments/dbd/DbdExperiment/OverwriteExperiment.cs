using System.Text;
using MongoDB.Bson;
using MongoDB.Driver;
using Npgsql;

namespace DbdExperiment;

// Experiment 6 (H3): what protects a finished release against a late review?
// A rejection is sent to releases that are already approved or withdrawn, while the guards are removed one by one:
//   both guards  - the review as built: the release must be waiting, and only pending entries are updated
//   entry guard  - no check of revision and status, only pending entries are updated ($[p] / WHERE ... IS NULL)
//   no guard     - every entry of the release is updated
// The last part repeats 'no guard' in MongoDB with a validator that holds the same rules as schema.sql.
public sealed class OverwriteExperiment(NpgsqlDataSource source, PostgresStore postgres, IMongoDatabase database, MongoStore mongo)
{
    private const int ReleasesPerCase = 100;
    private const int DocumentValidationFailure = 121;
    private readonly IMongoCollection<BsonDocument> _releases = database.GetCollection<BsonDocument>("releases");

    private enum Guard { Both, EntryOnly, None }

    private sealed record Snapshot(string History, string Status, long Events);

    public async Task<string> RunAsync(string schemaSql)
    {
        List<Release> releases = DataGenerator.Generate(10_000);
        StringBuilder report = new("## 6 late rejection of a finished release (H3)\n\n");
        report.AppendLine($"{ReleasesPerCase} releases per row. Numbers are releases where something changed.\n");
        report.AppendLine("| Release | Guards | Database | History changed | Status changed | Extra event | Refused by a constraint |\n|---|---|---|---|---|---|---|");

        foreach (Guard guard in Enum.GetValues<Guard>())
        {
            await postgres.ResetAsync(schemaSql);
            await Task.WhenAll(postgres.LoadAsync(releases), mongo.LoadAsync(releases));
            foreach (string status in new[] { Statuses.Approved, Statuses.Withdrawn })
            {
                Release[] targets = releases.Where(r => r.Status == status).Take(ReleasesPerCase).ToArray();
                if (targets.Length != ReleasesPerCase)
                {
                    throw new InvalidOperationException($"Only {targets.Length} releases with status {status}.");
                }

                report.AppendLine(await AttackAsync("PostgreSQL", status, guard, targets, RejectInPostgresAsync, PostgresSnapshotAsync));
                report.AppendLine(await AttackAsync("MongoDB", status, guard, targets, RejectInMongoAsync, MongoSnapshotAsync));
            }
        }

        await ValidatorAsync(releases, report);
        return report.ToString();
    }

    private async Task ValidatorAsync(List<Release> releases, StringBuilder report)
    {
        await mongo.LoadAsync(releases);
        BsonDocument rules = new("$expr", new BsonDocument("$and", new BsonArray(DataGenerator.Properties.Select(PropertyRules))));
        long invalid = await _releases.CountDocumentsAsync(new BsonDocument("$nor", new BsonArray { rules }));
        await database.RunCommandAsync<BsonDocument>(new BsonDocument { { "collMod", "releases" }, { "validator", rules }, { "validationLevel", "strict" }, { "validationAction", "error" } });

        report.AppendLine($"\n### MongoDB with validator\n\nGenerated releases that break the rules: {invalid} of {releases.Count}.\n");
        report.AppendLine("| Release | Guards | Database | History changed | Status changed | Extra event | Refused by the validator |\n|---|---|---|---|---|---|---|");
        foreach (string status in new[] { Statuses.Approved, Statuses.Withdrawn })
        {
            Release[] targets = releases.Where(r => r.Status == status).Take(ReleasesPerCase).ToArray();
            report.AppendLine(await AttackAsync("MongoDB + validator", status, Guard.None, targets, RejectInMongoAsync, MongoSnapshotAsync));
        }

        Release[] waiting = releases.Where(r => r.Status == Statuses.AwaitingQc).Take(5).ToArray();
        report.AppendLine("\n| Write | Accepted |\n|---|---|");
        report.AppendLine($"| Normal approval | {await mongo.ReviewAsync(waiting[0], approve: true)} |");
        report.AppendLine($"| Normal rejection | {await mongo.ReviewAsync(waiting[1], approve: false)} |");
        report.AppendLine($"| New pending entry after the rejection | {await TryUpdateAsync(waiting[1], Push(2, decided: false))} |");
        report.AppendLine($"| Rejection with a blank comment | {await TryUpdateAsync(waiting[2], new BsonDocument("$set", new BsonDocument { { "properties.title.0.reviewedAt", DateTime.UtcNow }, { "properties.title.0.approved", false }, { "properties.title.0.comment", " " } }))} |");
        report.AppendLine($"| Second pending entry | {await TryUpdateAsync(waiting[3], Push(2, decided: false))} |");
        report.AppendLine($"| Same revision twice | {await TryUpdateAsync(waiting[4], Push(1, decided: true))} |");
    }

    // The same rules as the constraints on property_entries, for one property.
    private static BsonDocument PropertyRules(string property)
    {
        string entries = $"$properties.{property}";
        BsonDocument revisions = new("$map", new BsonDocument { { "input", entries }, { "as", "e" }, { "in", "$$e.revision" } });
        BsonDocument pending = new("$filter", new BsonDocument { { "input", entries }, { "as", "e" }, { "cond", new BsonDocument("$and", new BsonArray { IsNull("reviewedAt"), IsNull("withdrawnAt") }) } });
        BsonDocument hasComment = new("$ne", new BsonArray { new BsonDocument("$trim", new BsonDocument("input", new BsonDocument("$ifNull", new BsonArray { "$$e.comment", "" }))), "" });
        BsonDocument entryRules = new("$and", new BsonArray
        {
            new BsonDocument("$or", new BsonArray { new BsonDocument("$ne", new BsonArray { "$$e.approved", false }), hasComment }),
            new BsonDocument("$eq", new BsonArray { IsNull("approved"), IsNull("reviewedAt") }),
            new BsonDocument("$or", new BsonArray { IsNull("reviewedAt"), IsNull("withdrawnAt") })
        });
        return new BsonDocument("$and", new BsonArray
        {
            new BsonDocument("$allElementsTrue", new BsonArray { new BsonDocument("$map", new BsonDocument { { "input", entries }, { "as", "e" }, { "in", entryRules } }) }),
            new BsonDocument("$lte", new BsonArray { new BsonDocument("$size", pending), 1 }),
            new BsonDocument("$eq", new BsonArray { new BsonDocument("$size", entries), new BsonDocument("$size", new BsonDocument("$setUnion", new BsonArray { revisions })) })
        });
    }

    private static BsonDocument IsNull(string field) =>
        new("$eq", new BsonArray { new BsonDocument("$ifNull", new BsonArray { $"$$e.{field}", BsonNull.Value }), BsonNull.Value });

    private static BsonDocument Push(int revision, bool decided) => new("$push", new BsonDocument("properties.title", new BsonDocument
    {
        { "content", "New title" }, { "revision", revision }, { "reviewedAt", decided ? DateTime.UtcNow : BsonNull.Value },
        { "approved", decided ? true : BsonNull.Value }, { "comment", BsonNull.Value }, { "withdrawnAt", BsonNull.Value }
    }));

    private async Task<bool> TryUpdateAsync(Release release, BsonDocument update)
    {
        try
        {
            return (await _releases.UpdateOneAsync(ById(release.Id), update)).ModifiedCount == 1;
        }
        catch (MongoWriteException exception) when (exception.WriteError.Code == DocumentValidationFailure)
        {
            return false;
        }
    }

    private static async Task<string> AttackAsync(string name, string status, Guard guard, Release[] targets,
        Func<Release, Guard, Task<bool>> reject, Func<Guid, Task<Snapshot>> read)
    {
        int history = 0;
        int statuses = 0;
        int events = 0;
        int refused = 0;
        foreach (Release release in targets)
        {
            Snapshot before = await read(release.Id);
            refused += await reject(release, guard) ? 0 : 1;
            Snapshot after = await read(release.Id);
            history += before.History != after.History ? 1 : 0;
            statuses += before.Status != after.Status ? 1 : 0;
            events += after.Events > before.Events ? 1 : 0;
        }

        return $"| {status} | {guard} | {name} | {history} | {statuses} | {events} | {refused} |";
    }

    // Returns false if a constraint refused the write. The transaction is then rolled back.
    private async Task<bool> RejectInPostgresAsync(Release release, Guard guard)
    {
        string releaseGuard = guard == Guard.Both ? " AND current_revision = $2 AND status IN ('AwaitingQc', 'ReadyForRecheck')" : " AND $2 > 0";
        string entryGuard = guard == Guard.None ? "" : " AND reviewed_at IS NULL AND withdrawn_at IS NULL";
        await using NpgsqlConnection connection = await source.OpenConnectionAsync();
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync();
        try
        {
            if (await ExecuteAsync(connection, $"UPDATE releases SET status = 'ReturnedForFixes' WHERE release_id = $1{releaseGuard}", release.Id, release.CurrentRevision) == 0)
            {
                return true;
            }

            await ExecuteAsync(connection, $"UPDATE property_entries SET reviewed_at = now(), approved = false, comment = $2 WHERE release_id = $1{entryGuard}", release.Id, PostgresStore.ReviewComment);
            await ExecuteAsync(connection, "INSERT INTO outbox (event_id, release_id, type, revision, occurred_at) VALUES (gen_random_uuid(), $1, 'ReleaseReturnedForFixes', $2, now())", release.Id, release.CurrentRevision);
            await transaction.CommitAsync();
            return true;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return false;
        }
    }

    private async Task<bool> RejectInMongoAsync(Release release, Guard guard)
    {
        BsonDocument filter = ById(release.Id);
        if (guard == Guard.Both)
        {
            filter.Add("currentRevision", release.CurrentRevision);
            filter.Add("status", new BsonDocument("$in", new BsonArray { Statuses.AwaitingQc, Statuses.ReadyForRecheck }));
        }

        string position = guard == Guard.None ? "$[]" : "$[p]";
        BsonDocument set = new("status", Statuses.ReturnedForFixes);
        foreach (string property in DataGenerator.Properties)
        {
            set.Add($"properties.{property}.{position}.reviewedAt", DateTime.UtcNow);
            set.Add($"properties.{property}.{position}.approved", false);
            set.Add($"properties.{property}.{position}.comment", PostgresStore.ReviewComment);
        }

        BsonDocument returned = new() { { "eventId", Guid.NewGuid().ToString() }, { "type", "ReleaseReturnedForFixes" }, { "revision", release.CurrentRevision }, { "at", DateTime.UtcNow } };
        UpdateOptions options = new();
        if (guard != Guard.None)
        {
            options.ArrayFilters = [new BsonDocumentArrayFilterDefinition<BsonDocument>(new BsonDocument { { "p.reviewedAt", BsonNull.Value }, { "p.withdrawnAt", BsonNull.Value } })];
        }

        try
        {
            await _releases.UpdateOneAsync(filter, new BsonDocument { { "$set", set }, { "$push", new BsonDocument("outbox", returned) } }, options);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError.Code == DocumentValidationFailure)
        {
            return false;
        }
    }

    private async Task<Snapshot> PostgresSnapshotAsync(Guid id) => new(
        await postgres.RowsAsTextAsync(PostgresStore.HistorySql, id),
        await postgres.RowsAsTextAsync("SELECT status FROM releases WHERE release_id = $1", id),
        await postgres.ReadAsync("SELECT event_id FROM outbox WHERE release_id = $1", id));

    private async Task<Snapshot> MongoSnapshotAsync(Guid id)
    {
        BsonDocument document = await _releases.Find(ById(id)).SingleAsync();
        return new Snapshot(document["properties"].ToJson(), document["status"].AsString, document["outbox"].AsBsonArray.Count);
    }

    private static BsonDocument ById(Guid id) => new("_id", new BsonBinaryData(id, GuidRepresentation.Standard));

    private static async Task<int> ExecuteAsync(NpgsqlConnection connection, string sql, params object[] values)
    {
        await using NpgsqlCommand command = new(sql, connection);
        foreach (object value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return await command.ExecuteNonQueryAsync();
    }
}
