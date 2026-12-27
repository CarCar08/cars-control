using CarsControl.Core.Startup;

namespace CarsControl.Core.Health;

/// <summary>
/// The "startup speed" summary on Health › Sleep &amp; boot: a typical start-up time, which start-up entry a slow app
/// in Windows' log belongs to (so it can be switched off in one click), and before/after a change you made.
/// </summary>
public static class StartupSpeed
{
    public const int Window = 10;

    /// <summary>The middle of the newest <see cref="Window"/> start-ups, so one odd boot doesn't move it.</summary>
    public static TimeSpan? Typical(IEnumerable<BootRecord> boots)
    {
        var times = boots.OrderByDescending(b => b.At).Take(Window).Select(b => b.Boot).Order().ToList();
        if (times.Count == 0) return null;
        var mid = times.Count / 2;
        return times.Count % 2 == 1 ? times[mid] : TimeSpan.FromTicks((times[mid - 1].Ticks + times[mid].Ticks) / 2);
    }

    /// <summary>Typical start-up before and after <paramref name="changed"/>; null until there's a boot on both sides.</summary>
    public static (TimeSpan Before, TimeSpan After, int AfterCount)? Compare(IReadOnlyList<BootRecord> boots, DateTime changed)
    {
        var after = boots.Where(b => b.At > changed).ToList();
        var before = Typical(boots.Where(b => b.At <= changed));
        return before is { } x && Typical(after) is { } y ? (x, y, after.Count) : null;
    }

    /// <summary>
    /// The start-up entry (your Run entries, Startup folder, machine-wide Run) behind a slow app, matched by program
    /// file name or by name. Only apps: drivers and services stay on their own pages. Protected entries never match.
    /// </summary>
    public static StartupItem? Match(SlowItem slow, IReadOnlyList<StartupItem> items)
    {
        if (slow.Kind != "App") return null;
        var file = Stem(slow.File);
        return items.FirstOrDefault(i => i.Kind is StartupKind.Run or StartupKind.Folder
            && !StartupWriter.IsPermanentlyProtected(i)
            && ((file is not null && string.Equals(Stem(i.Exe), file, StringComparison.OrdinalIgnoreCase))
                || string.Equals(i.Name, slow.Name, StringComparison.OrdinalIgnoreCase)));
    }

    private static string? Stem(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : System.IO.Path.GetFileNameWithoutExtension(path.Trim().Trim('"'));
}
