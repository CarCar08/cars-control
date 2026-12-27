using CarsControl.Contracts;
using CarsControl.Core.Data;

namespace CarsControl.Core.Updates;

/// <summary>An app whose update failed several times in a row for the same version.</summary>
public sealed record FailureStreak(int Count, DateTime Last, string? Message, DateTime HeldUntil)
{
    /// <summary>One plain sentence for the row: what happened and when it will be tried again.</summary>
    public string Explain() =>
        $"Failed {Count} times in a row" + (string.IsNullOrWhiteSpace(Message) ? "" : $": {Message.TrimEnd('.', ' ')}") +
        $". Not retried automatically until a newer version comes out or {HeldUntil:MMM d}. Tick it to try again now.";
}

/// <summary>
/// The same update failing every night helps nobody (ChatGPT's Store package failed 14 times in a row on one PC, five of
/// them from maintenance). After <see cref="Threshold"/> failures in a row for the same version, unattended runs and the
/// default ticks leave the app alone for <see cref="HoldDays"/> days, or until a newer version appears. You can always tick
/// it and try again by hand.
/// </summary>
public static class RepeatFailures
{
    public const int Threshold = 3;
    public const int HoldDays = 14;

    /// <param name="history">The app's history rows, newest first.</param>
    public static FailureStreak? Find(IEnumerable<HistoryEntry> history, string? availableVersion, DateTime now)
    {
        int count = 0;
        DateTime last = default;
        string? message = null;
        foreach (var e in history)
        {
            if (e.Kind != "update") continue;
            if (e.Status == "Succeeded") break;                                   // it worked since: streak over
            if (e.Status is not ("Failed" or "NotFound")) continue;               // dry runs, skips, cancels say nothing
            if (availableVersion is not null && e.ToVersion is not null && e.ToVersion != availableVersion) break; // an older version's failures
            if (count++ == 0) { last = e.Started; message = e.Message; }
        }
        if (count < Threshold) return null;
        var until = last.AddDays(HoldDays);
        return until > now ? new FailureStreak(count, last, Tidy(message), until) : null;
    }

    public static FailureStreak? Find(CarsDb db, UpdateCandidate c, DateTime now) =>
        Find(db.ListHistory(30, targetKeys: [c.Key]), c.AvailableVersion, now);

    // History messages may carry a "(Scheduled maintenance)" origin tag; the row doesn't need it.
    private static string? Tidy(string? m)
    {
        if (string.IsNullOrWhiteSpace(m)) return null;
        var i = m.LastIndexOf(" (", StringComparison.Ordinal);
        return i > 0 && m.EndsWith(')') ? m[..i] : m;
    }
}
