using CarsControl.Contracts;
using CarsControl.Core.Data;

namespace CarsControl.Core.Updates;

/// <summary>
/// Some winget packages are only a small launcher installer: winget reports success within seconds and the app's own
/// updater is supposed to do the rest, often much later or never (Logitech G HUB and Roblox, 2026-11-05). When an update
/// "succeeds" quickly without changing the version twice in a row, C.A.R.S. offers to leave that app to its own updater.
/// A slow run that didn't change anything (the app was open, a restart is pending) doesn't count.
/// </summary>
public static class LauncherInstallers
{
    public const int Threshold = 2;
    public static readonly TimeSpan Quick = TimeSpan.FromSeconds(60);

    private static string Key(UpdateCandidate c) => "unchanged-quick:" + c.Key;

    /// <summary>Records one finished winget update and returns how many quick unchanged runs in a row this app has had.</summary>
    public static int Record(CarsDb db, UpdateCandidate c, UpdateRunResult r, TimeSpan took)
    {
        if (c.Source != UpdateSource.Winget || r.Status != OpStatus.Succeeded) return Count(db, c);
        var n = r.Unchanged && took < Quick ? Count(db, c) + 1 : 0;
        db.SetSetting(Key(c), n == 0 ? null : n.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return n;
    }

    public static int Count(CarsDb db, UpdateCandidate c) =>
        int.TryParse(db.GetSetting(Key(c)), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;

    public static bool ShouldOffer(int count) => count >= Threshold;

    public static string Explanation(string title) =>
        $"This is the second time winget finished in seconds without changing {title}. Its winget package only starts the app's own updater, so {title} is better left to update itself.";
}
