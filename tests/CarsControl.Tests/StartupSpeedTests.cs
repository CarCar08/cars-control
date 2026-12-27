using CarsControl.Core.Health;
using CarsControl.Core.Startup;
using Xunit;

namespace CarsControl.Tests;

public sealed class StartupSpeedTests
{
    private static BootRecord Boot(int day, int seconds) =>
        new(new DateTime(2026, 12, day, 8, 0, 0), TimeSpan.FromSeconds(seconds), default, default, default, default, default);

    private static StartupItem Item(string name, string? exe, StartupKind kind = StartupKind.Run) =>
        new($"run:HKCU:{name}", kind, StartupScope.You, name, exe ?? name, exe, null, true, "test");

    [Fact]
    public void Typical_is_the_middle_of_the_newest_ten()
    {
        Assert.Null(StartupSpeed.Typical([]));
        Assert.Equal(TimeSpan.FromSeconds(30), StartupSpeed.Typical([Boot(1, 20), Boot(2, 30), Boot(3, 200)]));
        Assert.Equal(TimeSpan.FromSeconds(25), StartupSpeed.Typical([Boot(1, 20), Boot(2, 30)]));
        var boots = Enumerable.Range(1, 12).Select(d => Boot(d, d <= 2 ? 500 : 40)).ToList(); // the two slow ones are too old
        Assert.Equal(TimeSpan.FromSeconds(40), StartupSpeed.Typical(boots));
    }

    [Fact]
    public void Before_and_after_need_a_start_up_on_both_sides()
    {
        var boots = new[] { Boot(1, 60), Boot(2, 50), Boot(4, 30) };
        var c = StartupSpeed.Compare(boots, new DateTime(2026, 12, 3));
        Assert.Equal((TimeSpan.FromSeconds(55), TimeSpan.FromSeconds(30), 1), c);
        Assert.Null(StartupSpeed.Compare(boots, new DateTime(2026, 12, 5)));
    }

    [Fact]
    public void A_slow_app_matches_its_start_up_entry_by_file_or_name()
    {
        var items = new[] { Item("Steam", @"C:\Program Files (x86)\Steam\steam.exe"), Item("Chat", @"C:\Apps\chat.exe") };
        Assert.Equal("Steam", StartupSpeed.Match(new SlowItem("App", "Steam Client Bootstrapper", default, "steam.exe"), items)?.Name);
        Assert.Equal("Chat", StartupSpeed.Match(new SlowItem("App", "chat", default), items)?.Name);
        Assert.Null(StartupSpeed.Match(new SlowItem("App", "Other", default, "other.exe"), items));
        Assert.Null(StartupSpeed.Match(new SlowItem("Driver", "Steam", default, "steam.exe"), items));
        Assert.Null(StartupSpeed.Match(new SlowItem("App", "Steam", default, "steam.exe"), [Item("Steam", null, StartupKind.Task)]));
    }

    [Fact]
    public void A_protected_entry_never_gets_a_switch()
    {
        var items = new[] { Item("Tailscale", @"C:\Program Files\Tailscale\tailscale-ipn.exe") };
        Assert.Equal(StartupWriter.IsPermanentlyProtected(items[0]), StartupSpeed.Match(new SlowItem("App", "Tailscale", default), items) is null);
    }
}
