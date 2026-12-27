using System.IO;
using System.Text.RegularExpressions;

namespace CarsControl.Core.Maintenance;

/// <summary>
/// Is Steam downloading or updating a game right now? Maintenance waits for it: a download already uses the
/// network and the disk, and it usually means you're about to play. Read from Steam's own files, nothing is
/// asked of Steam: a library's <c>steamapps\downloading</c> folder that was written to in the last few minutes,
/// or an <c>appmanifest_*.acf</c> whose StateFlags say "update running" (and isn't paused) and that Steam
/// rewrote recently (Steam updates it as bytes arrive; a stale flag after a crash doesn't count).
/// </summary>
public static partial class SteamDownloads
{
    public static readonly TimeSpan Fresh = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan FreshManifest = TimeSpan.FromMinutes(5);

    private const int UpdateRunning = 1024, UpdatePaused = 512;

    [GeneratedRegex("\"StateFlags\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex StateFlagsRx();

    public static bool IsDownloading(IEnumerable<string> libraryRoots, DateTime now)
    {
        foreach (var root in libraryRoots)
        {
            try
            {
                var apps = Path.Combine(root, "steamapps");
                if (!Directory.Exists(apps)) continue;
                var downloading = Path.Combine(apps, "downloading");
                if (Directory.Exists(downloading)
                    && new DirectoryInfo(downloading).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
                        .Any(e => now - e.LastWriteTime < Fresh)) return true;
                foreach (var m in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
                    if (now - File.GetLastWriteTime(m) < FreshManifest && Running(File.ReadAllText(m))) return true;
            }
            catch (IOException)
            {
                // A library on an unplugged or busy drive: it isn't downloading anything we can see.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
        return false;
    }

    internal static bool Running(string manifest) =>
        StateFlagsRx().Match(manifest) is { Success: true } m
        && int.TryParse(m.Groups[1].Value, out var flags)
        && (flags & UpdateRunning) != 0 && (flags & UpdatePaused) == 0;
}
