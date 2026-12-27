using CarsControl.Core.Maintenance;
using CarsControl.Core.Settings;
using Xunit;

namespace CarsControl.Tests;

public sealed class SteamDownloadTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cars-steam-" + Guid.NewGuid().ToString("N"));
    private readonly string _apps;

    public SteamDownloadTests()
    {
        _apps = Path.Combine(_root, "steamapps");
        Directory.CreateDirectory(_apps);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { /* temp folder */ }
    }

    private static string Manifest(int flags) => "\"AppState\"\n{\n\t\"appid\"\t\t\"123\"\n\t\"StateFlags\"\t\t\"" + flags + "\"\n}\n";

    private void WriteManifest(int flags, DateTime written)
    {
        var p = Path.Combine(_apps, "appmanifest_123.acf");
        File.WriteAllText(p, Manifest(flags));
        File.SetLastWriteTime(p, written);
    }

    [Fact]
    public void Idle_library_is_not_downloading()
    {
        WriteManifest(4, DateTime.Now); // fully installed
        Assert.False(SteamDownloads.IsDownloading([_root], DateTime.Now));
        Assert.False(SteamDownloads.IsDownloading([Path.Combine(_root, "missing")], DateTime.Now));
    }

    [Fact]
    public void Recently_written_downloading_folder_counts_but_an_old_one_does_not()
    {
        var d = Directory.CreateDirectory(Path.Combine(_apps, "downloading", "123"));
        var f = Path.Combine(d.FullName, "chunk.bin");
        File.WriteAllText(f, "x");
        Assert.True(SteamDownloads.IsDownloading([_root], DateTime.Now));
        var old = DateTime.Now.AddMinutes(-30);
        File.SetLastWriteTime(f, old);
        d.LastWriteTime = old;
        new DirectoryInfo(Path.Combine(_apps, "downloading")).LastWriteTime = old;
        Assert.False(SteamDownloads.IsDownloading([_root], DateTime.Now));
    }

    [Theory]
    [InlineData(1026, 0, true)]   // update required + running, just written
    [InlineData(1026, 30, false)] // flag left behind after a crash: not rewritten for 30 minutes
    [InlineData(1538, 0, false)]  // paused (512)
    [InlineData(4, 0, false)]     // fully installed
    public void Manifest_flags_decide(int flags, int minutesAgo, bool expected)
    {
        WriteManifest(flags, DateTime.Now.AddMinutes(-minutesAgo));
        Assert.Equal(expected, SteamDownloads.IsDownloading([_root], DateTime.Now));
    }

    [Fact]
    public void Busy_reason_names_the_first_thing_in_the_way_and_respects_the_switches()
    {
        var s = new MaintenanceSettings();
        Assert.Null(MaintenanceSchedule.BusyReason(s, false, false, 99)); // GPU check is off by default
        Assert.Equal("a full-screen app is open", MaintenanceSchedule.BusyReason(s, true, true, null));
        Assert.Equal("Steam is downloading", MaintenanceSchedule.BusyReason(s, false, true, null));
        s.WaitForSteamDownloads = false;
        Assert.Null(MaintenanceSchedule.BusyReason(s, false, true, null));
        s.WaitWhileGpuBusy = true;
        Assert.Null(MaintenanceSchedule.BusyReason(s, false, false, 69));
        Assert.Equal("the graphics card is busy", MaintenanceSchedule.BusyReason(s, false, false, 70));
        Assert.Null(MaintenanceSchedule.BusyReason(s, false, false, null)); // no NVIDIA card: nothing to read
    }

    [Fact]
    public void Away_time_defaults_to_fifteen_minutes()
    {
        Assert.Equal(15, new MaintenanceSettings().IdleMinutes);
        Assert.True(new MaintenanceSettings().WaitForSteamDownloads);
        Assert.False(new MaintenanceSettings().WaitWhileGpuBusy);
    }
}
