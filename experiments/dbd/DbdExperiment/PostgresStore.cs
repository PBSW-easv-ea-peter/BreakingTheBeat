using System.Globalization;
using System.Text;
using Npgsql;
using NpgsqlTypes;

namespace DbdExperiment;

public sealed class PostgresStore(NpgsqlDataSource source) : IAsyncDisposable
{
    // A1. LATERAL finds the latest entry of each property, for the 20 selected releases only.
    public const string QueueSql = """
        SELECT r.release_id, r.status, r.submitted_at, r.current_revision, r.latest_comment,
               t.content AS title, v.content AS version, e.content AS ean
        FROM (SELECT * FROM releases WHERE status = 'AwaitingQc' ORDER BY submitted_at LIMIT 20) r
        LEFT JOIN LATERAL (SELECT content FROM property_entries p WHERE p.release_id = r.release_id AND p.property = 'title' ORDER BY revision DESC LIMIT 1) t ON true
        LEFT JOIN LATERAL (SELECT content FROM property_entries p WHERE p.release_id = r.release_id AND p.property = 'version' ORDER BY revision DESC LIMIT 1) v ON true
        LEFT JOIN LATERAL (SELECT content FROM property_entries p WHERE p.release_id = r.release_id AND p.property = 'ean' ORDER BY revision DESC LIMIT 1) e ON true
        ORDER BY r.submitted_at
        """;

    // A6.
    public const string HistorySql = """
        SELECT property, revision, content, reviewed_at, approved, comment, withdrawn_at
        FROM property_entries WHERE release_id = $1 ORDER BY property, revision
        """;

    // Experiment 5: across all releases.
    public const string RejectionsSql = """
        SELECT property, count(*) FROM property_entries WHERE approved = false GROUP BY property ORDER BY count(*) DESC
        """;

    public async Task ResetAsync(string schemaSql)
    {
        await ExecuteAsync("DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
        await ExecuteAsync(schemaSql);
    }

    public async Task ExecuteAsync(string sql)
    {
        await using NpgsqlCommand command = source.CreateCommand(sql);
        command.CommandTimeout = 120;
        await command.ExecuteNonQueryAsync();
    }

    // Text COPY: works whether the schema uses text, varchar or enum types.
    public async Task LoadAsync(List<Release> releases)
    {
        await using NpgsqlConnection connection = await source.OpenConnectionAsync();
        await using (TextWriter writer = await connection.BeginTextImportAsync(
            "COPY releases (release_id, submitted_at, current_revision, approved_revision, status, latest_comment, latest_comment_at, withdrawn_at) FROM STDIN (FORMAT csv)"))
        {
            foreach (Release r in releases)
            {
                await writer.WriteAsync(Csv(r.Id, r.SubmittedAt, r.CurrentRevision, r.ApprovedRevision, r.Status, r.LatestComment, r.LatestCommentAt, r.WithdrawnAt));
            }
        }

        await using (TextWriter writer = await connection.BeginTextImportAsync(
            "COPY property_entries (release_id, property, revision, content, reviewed_at, approved, comment, withdrawn_at) FROM STDIN (FORMAT csv)"))
        {
            foreach (Release r in releases)
            {
                foreach (Entry e in r.Entries)
                {
                    await writer.WriteAsync(Csv(r.Id, e.Property, e.Revision, e.Content, e.ReviewedAt, e.Approved, e.Comment, e.WithdrawnAt));
                }
            }
        }
    }

    public async Task<int> ReadAsync(string sql, Guid? id = null)
    {
        await using NpgsqlCommand command = source.CreateCommand(sql);
        if (id is not null)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = id.Value });
        }

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        object[] values = new object[reader.FieldCount];
        int rows = 0;
        while (await reader.ReadAsync())
        {
            reader.GetValues(values);
            rows++;
        }

        return rows;
    }

    public async Task<string> RowsAsTextAsync(string sql, Guid? id = null)
    {
        await using NpgsqlCommand command = source.CreateCommand(sql);
        if (id is not null)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = id.Value });
        }

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        StringBuilder text = new();
        while (await reader.ReadAsync())
        {
            object[] values = new object[reader.FieldCount];
            reader.GetValues(values);
            text.AppendLine(string.Join(" ", values));
        }

        return text.ToString();
    }

    // The conditional UPDATE comes first: it locks the row, so a concurrent review waits and then
    // sees the new status (READ COMMITTED re-evaluates the WHERE clause).
    public async Task<bool> ReviewAsync(Release release, bool approve)
    {
        await using NpgsqlConnection connection = await source.OpenConnectionAsync();
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync();
        if (await UpdateReleaseAsync(connection, release, approve) == 0)
        {
            return false;
        }

        await UpdateEntriesAsync(connection, release, approve);
        await InsertOutboxAsync(connection, release, approve);
        await transaction.CommitAsync();
        return true;
    }

    // Experiment 3: the client fails between the entries and the status.
    public async Task FailingReviewAsync(Release release, bool useTransaction)
    {
        await using NpgsqlConnection connection = await source.OpenConnectionAsync();
        await using NpgsqlTransaction? transaction = useTransaction ? await connection.BeginTransactionAsync() : null;
        await UpdateEntriesAsync(connection, release, approve: true);
        throw new SimulatedCrashException();
    }

    public async Task<ReviewState> GetStateAsync(Guid id)
    {
        await using NpgsqlCommand command = source.CreateCommand("""
            SELECT r.status::text,
                   (SELECT count(*) FROM property_entries p WHERE p.release_id = r.release_id AND p.reviewed_at IS NULL AND p.withdrawn_at IS NULL),
                   (SELECT count(*) FROM property_entries p WHERE p.release_id = r.release_id AND p.revision = r.current_revision AND p.approved = false),
                   (SELECT count(*) FROM outbox o WHERE o.release_id = r.release_id)
            FROM releases r WHERE r.release_id = $1
            """);
        command.Parameters.Add(new NpgsqlParameter { Value = id });
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return new ReviewState(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3));
    }

    private static async Task<int> UpdateReleaseAsync(NpgsqlConnection connection, Release release, bool approve)
    {
        await using NpgsqlCommand command = new("""
            UPDATE releases SET status = $1, approved_revision = $2, latest_comment = COALESCE($3, latest_comment), latest_comment_at = COALESCE($4, latest_comment_at)
            WHERE release_id = $5 AND current_revision = $6 AND status IN ('AwaitingQc', 'ReadyForRecheck')
            """, connection);
        command.Parameters.Add(Unknown(approve ? Statuses.Approved : Statuses.ReturnedForFixes));
        command.Parameters.Add(new NpgsqlParameter { Value = approve ? release.CurrentRevision : DBNull.Value, NpgsqlDbType = NpgsqlDbType.Integer });
        command.Parameters.Add(new NpgsqlParameter { Value = approve ? DBNull.Value : ReviewComment, NpgsqlDbType = NpgsqlDbType.Text });
        command.Parameters.Add(new NpgsqlParameter { Value = approve ? DBNull.Value : DateTime.UtcNow, NpgsqlDbType = NpgsqlDbType.TimestampTz });
        command.Parameters.Add(new NpgsqlParameter { Value = release.Id });
        command.Parameters.Add(new NpgsqlParameter { Value = release.CurrentRevision });
        return await command.ExecuteNonQueryAsync();
    }

    private static async Task UpdateEntriesAsync(NpgsqlConnection connection, Release release, bool approve)
    {
        await using NpgsqlCommand command = new("""
            UPDATE property_entries SET reviewed_at = $1, approved = $2, comment = $3
            WHERE release_id = $4 AND reviewed_at IS NULL AND withdrawn_at IS NULL
            """, connection);
        command.Parameters.Add(new NpgsqlParameter { Value = DateTime.UtcNow });
        command.Parameters.Add(new NpgsqlParameter { Value = approve });
        command.Parameters.Add(new NpgsqlParameter { Value = approve ? DBNull.Value : ReviewComment, NpgsqlDbType = NpgsqlDbType.Text });
        command.Parameters.Add(new NpgsqlParameter { Value = release.Id });
        await command.ExecuteNonQueryAsync();
    }

    private static async Task InsertOutboxAsync(NpgsqlConnection connection, Release release, bool approve)
    {
        await using NpgsqlCommand command = new(
            "INSERT INTO outbox (event_id, release_id, type, revision, occurred_at) VALUES ($1, $2, $3, $4, $5)", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = Guid.NewGuid() });
        command.Parameters.Add(new NpgsqlParameter { Value = release.Id });
        command.Parameters.Add(Unknown(approve ? "ReleaseApproved" : "ReleaseReturnedForFixes"));
        command.Parameters.Add(new NpgsqlParameter { Value = release.CurrentRevision });
        command.Parameters.Add(new NpgsqlParameter { Value = DateTime.UtcNow });
        await command.ExecuteNonQueryAsync();
    }

    public const string ReviewComment = "Rejected in the experiment";

    // Lets the server infer the type, so text and enum columns both work.
    private static NpgsqlParameter Unknown(string value) => new() { Value = value, NpgsqlDbType = NpgsqlDbType.Unknown };

    private static string Csv(params object?[] values)
    {
        IEnumerable<string> fields = values.Select(value => value switch
        {
            null => string.Empty,
            DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
            bool flag => flag ? "true" : "false",
            string text => $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)!
        });
        return string.Join(',', fields) + "\n";
    }

    public ValueTask DisposeAsync() => source.DisposeAsync();
}
