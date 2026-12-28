using System.Text;
using DbdExperiment;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Driver;
using Npgsql;

// Usage: dotnet run -c Release -- <sql folder> <results folder> [release counts | overwrite]
string sqlFolder = args.Length > 0 ? args[0] : "../sql";
string resultsFolder = args.Length > 1 ? args[1] : "../results";
bool overwriteOnly = args.Length > 2 && args[2] == "overwrite";
int[] counts = args.Length > 2 && !overwriteOnly ? args.Skip(2).Select(int.Parse).ToArray() : [10_000, 100_000];

string schemaSql = File.ReadAllText(Path.Combine(sqlFolder, "schema.sql"));
string indexSql = File.ReadAllText(Path.Combine(sqlFolder, "index_a1.sql"));
if (!schemaSql.Contains("CREATE TABLE releases", StringComparison.OrdinalIgnoreCase) || !indexSql.Contains("CREATE INDEX", StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine($"Write schema.sql and index_a1.sql in {Path.GetFullPath(sqlFolder)} first.");
    return 1;
}

Directory.CreateDirectory(resultsFolder);
NpgsqlDataSource source = NpgsqlDataSource.Create("Host=127.0.0.1;Port=55432;Username=postgres;Database=qc");
await using PostgresStore postgres = new(source);
IMongoDatabase database = new MongoClient("mongodb://127.0.0.1:57017").GetDatabase("qc");
MongoStore mongo = new(database);
StringBuilder report = new();

// Experiment 6 runs on its own, so the measured times in results.md are not overwritten.
if (overwriteOnly)
{
    string overwriteReport = await new OverwriteExperiment(source, postgres, database, mongo).RunAsync(schemaSql);
    Console.WriteLine(overwriteReport);
    File.WriteAllText(Path.Combine(resultsFolder, "overwrite.md"), overwriteReport);
    return 0;
}

foreach (int count in counts)
{
    Line($"\n## {count} releases\n");
    List<Release> releases = DataGenerator.Generate(count);
    await postgres.ResetAsync(schemaSql);
    await Task.WhenAll(postgres.LoadAsync(releases), mongo.LoadAsync(releases));
    await postgres.ExecuteAsync("VACUUM ANALYZE");
    Line($"Entries: {releases.Sum(r => r.Entries.Count)}. Times are median / p95, measured in the client.\n");
    Line("| Experiment | PostgreSQL | MongoDB |\n|---|---|---|");

    await CompareAsync("1 queue, no index", _ => postgres.ReadAsync(PostgresStore.QueueSql), _ => mongo.QueueAsync(), 1000, 4);
    await SavePlansAsync(count, "1-queue-no-index", PostgresStore.QueueSql, null, await mongo.ExplainQueueAsync());

    await postgres.ExecuteAsync(indexSql);
    await postgres.ExecuteAsync("ANALYZE");
    await mongo.CreateQueueIndexAsync();
    await CompareAsync("1 queue, index", _ => postgres.ReadAsync(PostgresStore.QueueSql), _ => mongo.QueueAsync(), 1000, 4);
    await SavePlansAsync(count, "1-queue-index", PostgresStore.QueueSql, null, await mongo.ExplainQueueAsync());

    Random random = new(1);
    Guid[] ids = Enumerable.Range(0, 1000).Select(_ => releases[random.Next(count)].Id).ToArray();
    await CompareAsync("2 history", i => postgres.ReadAsync(PostgresStore.HistorySql, ids[i]), i => mongo.HistoryAsync(ids[i]), 1000, 4);
    await SavePlansAsync(count, "2-history", PostgresStore.HistorySql, ids[0], await mongo.ExplainHistoryAsync(ids[0]));

    await CompareAsync("5 rejections per field", _ => postgres.ReadAsync(PostgresStore.RejectionsSql), _ => mongo.RejectionsAsync(), 30, 10);
    await SavePlansAsync(count, "5-rejections", PostgresStore.RejectionsSql, null, await mongo.ExplainRejectionsAsync());

    await CheckSameAnswersAsync(ids);
    if (count == counts[0])
    {
        await FailureExperimentAsync(releases);
        await ConcurrencyExperimentAsync(releases);
    }
}

File.WriteAllText(Path.Combine(resultsFolder, "results.md"), report.ToString());
return 0;

void Line(string text)
{
    Console.WriteLine(text);
    report.AppendLine(text);
}

async Task CompareAsync(string name, Func<int, Task> onPostgres, Func<int, Task> onMongo, int runs, double seconds)
{
    (Timing postgresTiming, Timing mongoTiming) = await Stopwatches.CompareAsync(onPostgres, onMongo, runs, seconds);
    Line($"| {name} | {postgresTiming} | {mongoTiming} |");
}

async Task SavePlansAsync(int count, string name, string sql, Guid? id, BsonDocument mongoPlan)
{
    string postgresPlan = await postgres.RowsAsTextAsync("EXPLAIN (ANALYZE, BUFFERS) " + sql, id);
    File.WriteAllText(Path.Combine(resultsFolder, $"{count}-{name}.postgres.txt"), postgresPlan);
    mongoPlan.Remove("serverInfo");
    File.WriteAllText(Path.Combine(resultsFolder, $"{count}-{name}.mongo.json"), mongoPlan.ToJson(new JsonWriterSettings { Indent = true }));
}

// A comparison is only valid if both databases return the same thing.
async Task CheckSameAnswersAsync(Guid[] ids)
{
    string postgresQueue = string.Join(" ", (await postgres.RowsAsTextAsync(PostgresStore.QueueSql)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(row => row.Split(' ')[0]));
    bool sameQueue = postgresQueue == await mongo.QueueIdsAsync();
    bool sameHistory = true;
    foreach (Guid id in ids.Take(100))
    {
        sameHistory &= await postgres.ReadAsync(PostgresStore.HistorySql, id) == await mongo.HistoryAsync(id);
    }

    string postgresRejections = (await postgres.RowsAsTextAsync(PostgresStore.RejectionsSql)).ReplaceLineEndings(" ").Trim();
    string mongoRejections = string.Join(" ", (await mongo.RejectionsAsync()).Select(d => $"{d["_id"]} {d["count"]}"));
    Line($"\nSame answers: queue={sameQueue}, history={sameHistory}, rejections={postgresRejections == mongoRejections} ({postgresRejections})");
}

async Task FailureExperimentAsync(List<Release> releases)
{
    Line("\n### 3 failure during a review\n\n| Variant | State afterwards | Consistent |\n|---|---|---|");
    Release[] targets = releases.Where(r => r.Status == Statuses.AwaitingQc).Take(4).ToArray();
    await RunAsync("PostgreSQL, one transaction", targets[0], r => postgres.FailingReviewAsync(r, useTransaction: true), postgres.GetStateAsync);
    await RunAsync("PostgreSQL, separate statements", targets[1], r => postgres.FailingReviewAsync(r, useTransaction: false), postgres.GetStateAsync);
    await RunAsync("MongoDB, one updateOne", targets[2], mongo.FailingReviewSingleAsync, mongo.GetStateAsync);
    await RunAsync("MongoDB, two updateOne", targets[3], mongo.FailingReviewSplitAsync, mongo.GetStateAsync);

    async Task RunAsync(string name, Release release, Func<Release, Task> review, Func<Guid, Task<ReviewState>> getState)
    {
        string failure = "no failure";
        try
        {
            await review(release);
        }
        catch (SimulatedCrashException exception)
        {
            failure = exception.Message;
        }

        ReviewState state = await getState(release.Id);
        Line($"| {name} | {state.Status}, pending {state.PendingEntries}, events {state.OutboxEvents} ({failure}) | {state.IsConsistent} |");
    }
}

async Task ConcurrencyExperimentAsync(List<Release> releases)
{
    Line("\n### 4 two simultaneous reviews (approve and reject)\n\n| Database | Releases | Exactly one winner | Consistent |\n|---|---|---|---|");
    Release[] targets = releases.Where(r => r.Status == Statuses.ReadyForRecheck).Take(200).ToArray();
    await RunAsync("PostgreSQL", postgres.ReviewAsync, postgres.GetStateAsync);
    await RunAsync("MongoDB", mongo.ReviewAsync, mongo.GetStateAsync);

    async Task RunAsync(string name, Func<Release, bool, Task<bool>> review, Func<Guid, Task<ReviewState>> getState)
    {
        int oneWinner = 0;
        int consistent = 0;
        foreach (Release release in targets)
        {
            bool[] wins = await Task.WhenAll(Task.Run(() => review(release, true)), Task.Run(() => review(release, false)));
            oneWinner += wins.Count(won => won) == 1 ? 1 : 0;
            ReviewState state = await getState(release.Id);
            bool winnerMatches = state.Status == (wins[0] ? Statuses.Approved : Statuses.ReturnedForFixes);
            consistent += state.IsConsistent && winnerMatches ? 1 : 0;
        }

        Line($"| {name} | {targets.Length} | {oneWinner} | {consistent} |");
    }
}
