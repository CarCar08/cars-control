using CarsControl.Core.Updates;
using CarsControl.Core.Winget;

namespace CarsControl.Tests;

public class PipRoutingTests
{
    // Real `pip list --outdated --format=json -v` output from this PC (2026-10-12), plus one shared package.
    private const string Outdated = """
        [{"name": "pillow_heif", "version": "1.7.0", "location": "C:\\Users\\alex\\AppData\\Roaming\\Python\\Python314\\site-packages", "installer": "pip", "latest_version": "1.8.1", "latest_filetype": "wheel"},
         {"name": "requests", "version": "2.31.0", "location": "C:\\Program Files\\Python314\\Lib\\site-packages", "installer": "pip", "latest_version": "2.32.3", "latest_filetype": "wheel"}]
        """;

    [Fact]
    public void Your_own_packages_update_as_you_and_shared_ones_need_admin() // the "2 updates that never go away" bug
    {
        var items = UpdateSources.ParsePipOutdated(Outdated, @"C:\Users\alex");
        var mine = items.Single(i => i.Title == "pillow_heif");
        var shared = items.Single(i => i.Title == "requests");
        Assert.False(mine.NeedsAdmin);
        Assert.True(shared.NeedsAdmin);
        Assert.Equal(@"C:\Users\alex\AppData\Roaming\Python\Python314\site-packages", mine.Location);
        Assert.All(items, i => Assert.False(i.SelectedByDefault));
    }

    [Fact]
    public void Output_without_locations_counts_as_shared() =>
        Assert.True(UpdateSources.ParsePipOutdated("""[{"name":"x","version":"1","latest_version":"2"}]""", @"C:\Users\alex").Single().NeedsAdmin);

    [Fact]
    public void Upgrades_your_copy_with_user_flag()
    {
        Assert.Contains("--user", PipInstall.UpgradeArgs("pypdf", user: true));
        Assert.DoesNotContain("--user", PipInstall.UpgradeArgs("pypdf", user: false));
        Assert.Equal("pypdf", PipInstall.UpgradeArgs("pypdf", user: true)[^1]);
    }

    [Fact]
    public void Reads_the_version_pip_show_reports() =>
        Assert.Equal("6.20.1", PipInstall.ParseShowVersion(["Name: pypdf", "Version: 6.20.1", "Summary: A pure-python PDF library"]));

    [Theory]
    [InlineData(@"C:\Users\alex\AppData\Roaming\Python\Python314\site-packages", true)]
    [InlineData(@"C:\Users\admin\AppData\Roaming\Python\Python314\site-packages", false)] // another user's profile
    [InlineData(@"C:\Program Files\Python314\Lib\site-packages", false)]
    [InlineData(null, false)]
    public void User_location(string? location, bool mine) => Assert.Equal(mine, PipInstall.IsUserLocation(location, @"C:\Users\alex"));
}

public class UpToDateTests
{
    [Fact]
    public void Wsl_comes_from_its_own_source_not_windows_update() // it ran twice on 2026-10-12 and the second "failed"
    {
        Assert.True(UpdateSources.CoveredByOtherSource("Windows Subsystem for Linux 3.0.3.0 (x64)"));
        Assert.False(UpdateSources.CoveredByOtherSource("2026-10 Cumulative Update for Windows 11"));
    }

    [Fact]
    public async Task Removing_an_app_that_is_already_gone_answers_at_once()
    {
        const string gone = "Contoso.NotInstalled_1.0.0.0_x64__8wekyb3d8bbwe";
        Assert.False(CarsControl.Core.Tweaks.StoreAddOnManager.IsInstalledForMe(gone));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var (ok, message) = await CarsControl.Core.Tweaks.StoreAddOnManager.RemoveAsync(gone, TimeSpan.FromSeconds(5));
        Assert.True(ok, message);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Optional_windows_updates_are_never_ticked_or_counted() // a dad's PC was offered 14 ancient Intel/Realtek drivers, all ticked
    {
        var optional = UpdateSources.ToCandidate(new WuUpdate("00000000-0000-0000-0000-000000000001", "INTEL - System - 7/18/1968 12:00:00 AM - 10.1.14.7", true, 1000, null, Optional: true), false);
        Assert.True(optional.IsOptional);
        Assert.False(optional.SelectedByDefault);
        Assert.StartsWith("Optional driver", optional.Note);

        var regular = UpdateSources.ToCandidate(new WuUpdate("00000000-0000-0000-0000-000000000002", "2026-10 Cumulative Update for Windows 11", false, 1000, "KB5099999"), false);
        Assert.False(regular.IsOptional);
        Assert.True(regular.SelectedByDefault);

        // What that PC actually returned: not marked optional, but not recommended either.
        var notRecommended = UpdateSources.ToCandidate(new WuUpdate("00000000-0000-0000-0000-000000000003", "Realtek - Net - 4/9/2015 12:00:00 AM - 9.1.409.2015", true, 1000, null, Optional: false, Recommended: false), false);
        Assert.True(notRecommended.IsOptional);
        Assert.False(notRecommended.SelectedByDefault);

        // A recommended driver on a PC set not to take drivers from Windows Update.
        var byPolicy = UpdateSources.ToCandidate(new WuUpdate("00000000-0000-0000-0000-000000000004", "Intel - net - 19.51.50.2", true, 1000, null), true);
        Assert.True(byPolicy.IsOptional);
        Assert.Contains("set not to take drivers", byPolicy.Note);
        Assert.False(UpdateSources.ToCandidate(new WuUpdate("00000000-0000-0000-0000-000000000005", "2026-10 Cumulative Update", false, 1000, "KB1"), true).IsOptional);
    }
    [Fact]
    public void Winget_with_nothing_newer_is_up_to_date_not_a_failure()
    {
        var r = WingetErrorMap.Interpret(-1978335189, ["No available upgrade found.", "No newer package versions are available from the configured sources."]);
        Assert.True(r.Ok);
        Assert.Equal("Already up to date", r.Message);
    }

    [Fact]
    public void A_phantom_update_is_still_reported() =>
        Assert.Equal(WingetFailure.NotApplicable, WingetErrorMap.Interpret(-1978335189, ["No applicable upgrade found."]).Failure);
}

public class WingetShowTests
{
    [Fact]
    public void Picks_the_release_notes_then_the_homepage()
    {
        string[] full =
        [
            "Found Git [Git.Git]", "Version: 2.45.0", "Publisher: The Git Development Community", "Publisher Url: https://gitforwindows.org",
            "Homepage: https://gitforwindows.org/home", "License: GPL-2.0", "Release Notes Url: https://github.com/git-for-windows/git/releases/tag/v2.45.0",
        ];
        Assert.Equal("https://github.com/git-for-windows/git/releases/tag/v2.45.0", CarsControl.Core.Winget.WingetShow.Parse(full).BestUrl);
        Assert.Equal("https://gitforwindows.org/home", CarsControl.Core.Winget.WingetShow.Parse(full.Where(l => !l.StartsWith("Release")).ToArray()).BestUrl);
        Assert.Null(CarsControl.Core.Winget.WingetShow.Parse(["Found X [X.X]", "Version: 1"]).BestUrl);
    }

    [Fact]
    public void Only_web_links_are_ever_opened()
    {
        var info = CarsControl.Core.Winget.WingetShow.Parse(["Release Notes Url: file:///C:/Windows/System32/calc.exe", "Homepage: javascript:alert(1)", "Publisher Url: ftp://example.com"]);
        Assert.Null(info.BestUrl);
    }
}

public class LauncherInstallerTests
{
    private static UpdateCandidate Winget(string id) => new() { Key = "winget:" + id, Source = UpdateSource.Winget, Title = id, PackageId = id, AvailableVersion = "2.0" };

    private static UpdateRunResult Unchanged => new(CarsControl.Contracts.OpStatus.Succeeded, "Updated", false, Unchanged: true);

    [Fact]
    public void Two_quick_unchanged_runs_in_a_row_offer_to_let_it_update_itself() // G HUB and Roblox, 2026-11-05
    {
        var path = Path.Combine(Path.GetTempPath(), $"cars-test-{Guid.NewGuid():N}.db");
        try
        {
            var db = new CarsControl.Core.Data.CarsDb(path);
            var c = Winget("Contoso.Launcher");
            Assert.False(LauncherInstallers.ShouldOffer(LauncherInstallers.Record(db, c, Unchanged, TimeSpan.FromSeconds(2))));
            Assert.True(LauncherInstallers.ShouldOffer(LauncherInstallers.Record(db, c, Unchanged, TimeSpan.FromSeconds(3))));

            // A slow run (app open, restart pending) or a real update starts over.
            var other = Winget("Contoso.Slow");
            LauncherInstallers.Record(db, other, Unchanged, TimeSpan.FromSeconds(2));
            Assert.Equal(0, LauncherInstallers.Record(db, other, Unchanged, TimeSpan.FromMinutes(5)));
            LauncherInstallers.Record(db, other, Unchanged, TimeSpan.FromSeconds(2));
            Assert.Equal(0, LauncherInstallers.Record(db, other, new(CarsControl.Contracts.OpStatus.Succeeded, "Updated", false), TimeSpan.FromSeconds(2)));

            // A failure says nothing either way.
            Assert.Equal(2, LauncherInstallers.Record(db, c, new(CarsControl.Contracts.OpStatus.Failed, "x", false), TimeSpan.FromSeconds(1)));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }

    [Fact]
    public void Your_self_updating_choice_keeps_winget_away()
    {
        var app = new CarsControl.Core.Models.AppEntry { Key = "k", Name = "Contoso", WingetId = "Contoso.App", Source = CarsControl.Core.Models.AppSource.Arp };
        Assert.Equal(CarsControl.Core.Models.UpdateChannel.Winget, CarsControl.Core.Inventory.ChannelClassifier.Classify(app));
        Assert.Equal(CarsControl.Core.Models.UpdateChannel.SelfUpdating, CarsControl.Core.Inventory.ChannelClassifier.Classify(app, ["contoso.app"]));
    }
}
