namespace DbdExperiment;

// Same seed = same data, so both databases and every run get identical releases.
// Follows the rules in ReleaseReviewRules: only a rejected property gets a new entry on resubmission.
public static class DataGenerator
{
    public static readonly string[] Properties = ["title", "version", "ean"];
    private static readonly DateTime Start = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static List<Release> Generate(int count, int seed = 24)
    {
        Random random = new(seed);
        List<Release> releases = new(count);
        for (int i = 0; i < count; i++)
        {
            releases.Add(Create(random, i));
        }

        return releases;
    }

    private static Release Create(Random random, int number)
    {
        byte[] idBytes = new byte[16];
        random.NextBytes(idBytes);

        // About 90 % are finished; the queue is the small remainder.
        double roll = random.NextDouble();
        string status = roll < 0.85 ? Statuses.Approved
            : roll < 0.90 ? Statuses.Withdrawn
            : roll < 0.94 ? Statuses.AwaitingQc
            : roll < 0.97 ? Statuses.ReadyForRecheck
            : Statuses.ReturnedForFixes;

        int submissions = status switch
        {
            Statuses.AwaitingQc => 1,
            Statuses.ReadyForRecheck => random.Next(2, 6),
            _ => random.Next(1, 6)
        };

        List<Entry> entries = [];
        List<string> toReview = [.. Properties];
        DateTime submittedAt = Start.AddMinutes(random.Next(0, 2 * 365 * 24 * 60));
        string? latestComment = null;
        DateTime? latestCommentAt = null;
        DateTime? withdrawnAt = null;

        for (int revision = 1; revision <= submissions; revision++)
        {
            bool last = revision == submissions;
            DateTime decidedAt = submittedAt.AddMinutes(random.Next(60, 5 * 24 * 60));
            bool pending = last && (status is Statuses.AwaitingQc or Statuses.ReadyForRecheck);
            bool withdrawn = last && status == Statuses.Withdrawn;
            bool returned = !last || status == Statuses.ReturnedForFixes;
            string? rejected = returned ? PickRejected(random, toReview) : null;

            foreach (string property in toReview)
            {
                string content = Content(property, number, revision);
                if (pending)
                {
                    entries.Add(new Entry(property, revision, content, null, null, null, null));
                }
                else if (withdrawn)
                {
                    entries.Add(new Entry(property, revision, content, null, null, null, decidedAt));
                }
                else if (property == rejected)
                {
                    latestComment = $"Please correct {property}, see guideline {random.Next(1, 40)}";
                    latestCommentAt = decidedAt;
                    entries.Add(new Entry(property, revision, content, decidedAt, false, latestComment, null));
                }
                else
                {
                    entries.Add(new Entry(property, revision, content, decidedAt, true, null, null));
                }
            }

            if (withdrawn)
            {
                withdrawnAt = decidedAt;
            }

            if (!last)
            {
                toReview = [rejected!];
                submittedAt = decidedAt.AddMinutes(random.Next(60, 10 * 24 * 60));
            }
        }

        return new Release(new Guid(idBytes), submittedAt, submissions, status == Statuses.Approved ? submissions : null,
            status, latestComment, latestCommentAt, withdrawnAt, entries);
    }

    // EAN is rejected most often, so experiment 5 has a known answer.
    private static string PickRejected(Random random, List<string> candidates)
    {
        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        double roll = random.NextDouble();
        return roll < 0.5 ? "ean" : roll < 0.8 ? "title" : "version";
    }

    private static string Content(string property, int number, int revision) => property switch
    {
        "title" => $"Release {number:D6} take {revision}",
        "version" => $"Original mix {revision}",
        _ => $"57{number:D8}{revision:D3}"
    };
}
