using CarsControl.Core.Alerts;
using CarsControl.Core.Settings;
using Xunit;

namespace CarsControl.Tests;

public sealed class ToastPolicyTests
{
    private static readonly TimeSpan Nine = TimeSpan.FromHours(9);
    private static DateTime At(int h, int m = 0, int day = 18) => new(2026, 12, day, h, m, 0);

    [Theory]
    [InlineData(ChatLevel.Quiet, false, false, ToastAction.Drop)]
    [InlineData(ChatLevel.Quiet, true, true, ToastAction.Drop)]
    [InlineData(ChatLevel.Normal, false, false, ToastAction.Hold)]
    [InlineData(ChatLevel.Everything, false, false, ToastAction.Show)]
    [InlineData(ChatLevel.Everything, true, false, ToastAction.Hold)]
    [InlineData(ChatLevel.Everything, false, true, ToastAction.Hold)]
    public void Decide_follows_the_level(ChatLevel level, bool quiet, bool game, ToastAction expected) =>
        Assert.Equal(expected, ToastPolicy.Decide(level, quiet, game));

    [Fact]
    public void Normal_summary_waits_for_its_time_and_comes_once_a_day()
    {
        Assert.False(ToastPolicy.DigestDue(ChatLevel.Normal, At(8, 30), null, Nine, false, false, true, 2));
        Assert.True(ToastPolicy.DigestDue(ChatLevel.Normal, At(9, 5), null, Nine, false, false, true, 2));
        Assert.False(ToastPolicy.DigestDue(ChatLevel.Normal, At(14), At(9, 5), Nine, false, false, true, 2));
        Assert.True(ToastPolicy.DigestDue(ChatLevel.Normal, At(9, 1, day: 19), At(9, 5), Nine, false, false, true, 1));
    }

    [Fact]
    public void Summary_never_appears_in_a_game_in_quiet_hours_when_away_or_with_nothing_waiting()
    {
        Assert.False(ToastPolicy.DigestDue(ChatLevel.Normal, At(10), null, Nine, false, true, true, 2));
        Assert.False(ToastPolicy.DigestDue(ChatLevel.Normal, At(10), null, Nine, true, false, true, 2));
        Assert.False(ToastPolicy.DigestDue(ChatLevel.Normal, At(10), null, Nine, false, false, false, 2));
        Assert.False(ToastPolicy.DigestDue(ChatLevel.Normal, At(10), null, Nine, false, false, true, 0));
        Assert.False(ToastPolicy.DigestDue(ChatLevel.Quiet, At(10), null, Nine, false, false, true, 3));
    }

    [Fact]
    public void Everything_flushes_held_items_at_the_first_calm_moment_even_after_a_summary_today()
    {
        Assert.True(ToastPolicy.DigestDue(ChatLevel.Everything, At(7), At(6), Nine, false, false, true, 1));
        Assert.False(ToastPolicy.DigestDue(ChatLevel.Everything, At(7), At(6), Nine, true, false, true, 1));
    }

    [Fact]
    public void One_item_keeps_its_wording_several_become_a_list_most_urgent_first()
    {
        var updates = new PendingToast(ToastKind.Updates, "5 updates ready", "Chrome, Git and 3 more", "refresh", At(3));
        var one = ToastPolicy.Build([updates])!;
        Assert.Equal("5 updates ready", one.Title);
        Assert.Equal(["Chrome, Git and 3 more"], one.Lines);
        Assert.Equal("refresh", one.Page);
        Assert.False(one.CanApprove);

        var approvals = new PendingToast(ToastKind.Approvals, "2 admin items are waiting", "x", "home", At(3));
        var maintenance = new PendingToast(ToastKind.Maintenance, "Scheduled maintenance finished", "4 updated", "history", At(3));
        var many = ToastPolicy.Build([maintenance, updates, approvals])!;
        Assert.Equal(["2 admin items are waiting", "5 updates ready", "Scheduled maintenance finished"], many.Lines);
        Assert.Equal("home", many.Page);
        Assert.True(many.CanApprove);
        Assert.Null(ToastPolicy.Build([]));
    }

    [Fact]
    public void Defaults_are_Normal_at_nine_and_survive_a_settings_round_trip()
    {
        var s = new NotifySettings();
        Assert.Equal(ChatLevel.Normal, s.Level);
        Assert.Equal("09:00", s.DigestTime);
        var json = System.Text.Json.JsonSerializer.Serialize(new CarsSettings { Notify = { Level = ChatLevel.Quiet } },
            new System.Text.Json.JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } });
        Assert.Contains("\"Quiet\"", json);
    }
}
