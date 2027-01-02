using System.Diagnostics;

namespace DbdExperiment;

public sealed class SimulatedCrashException(string message = "Client failed between two writes") : Exception(message);

public sealed record ReviewState(string Status, long PendingEntries, long RejectedEntries, long OutboxEvents)
{
    // Consistent = untouched (still waiting, no event) or fully decided (nothing pending, exactly one event).
    public bool IsConsistent => Status switch
    {
        Statuses.AwaitingQc or Statuses.ReadyForRecheck => PendingEntries > 0 && OutboxEvents == 0,
        Statuses.Approved => PendingEntries == 0 && RejectedEntries == 0 && OutboxEvents == 1,
        Statuses.ReturnedForFixes => PendingEntries == 0 && RejectedEntries > 0 && OutboxEvents == 1,
        _ => false
    };
}

public sealed record Timing(int Runs, double MedianMs, double P95Ms)
{
    public override string ToString() => FormattableString.Invariant($"{MedianMs:F2} / {P95Ms:F2} ms (n={Runs})");
}

public static class Stopwatches
{
    // Alternates between the databases, so background load hits both. Stops at the time limit,
    // but always takes at least 30 samples of each.
    public static async Task<(Timing Postgres, Timing Mongo)> CompareAsync(Func<int, Task> postgres, Func<int, Task> mongo, int maxRuns, double maxSeconds)
    {
        for (int i = 0; i < Math.Min(100, maxRuns / 10); i++)
        {
            await postgres(i);
            await mongo(i);
        }

        List<double> postgresTimes = [];
        List<double> mongoTimes = [];
        Stopwatch total = Stopwatch.StartNew();
        for (int i = 0; i < maxRuns && (i < 30 || total.Elapsed.TotalSeconds < maxSeconds); i++)
        {
            postgresTimes.Add(await MeasureAsync(postgres, i));
            mongoTimes.Add(await MeasureAsync(mongo, i));
        }

        return (Summarize(postgresTimes), Summarize(mongoTimes));
    }

    private static async Task<double> MeasureAsync(Func<int, Task> action, int i)
    {
        long start = Stopwatch.GetTimestamp();
        await action(i);
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private static Timing Summarize(List<double> times)
    {
        times.Sort();
        return new Timing(times.Count, times[times.Count / 2], times[(int)(times.Count * 0.95)]);
    }
}
