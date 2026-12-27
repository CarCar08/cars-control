using CarsControl.Core.Data;
using CarsControl.Core.Updates;
using CarsControl.Core.Winget;

namespace CarsControl.Tests;

public class RepeatFailureTests
{
    private static readonly DateTime Now = new(2026, 12, 18, 12, 0, 0);

    private static HistoryEntry H(int daysAgo, string status, string? to = "2.0", string? msg = "Windows says this version needs administrator rights to install (0x80073D28).", string kind = "update") =>
        new(0, Now.AddDays(-daysAgo), Now.AddDays(-daysAgo), kind, "winget:Contoso.StoreApp", "Contoso", "Winget", "1.0", to, false, status, -2147009240, msg, null);

    [Fact]
    public void Three_failures_in_a_row_for_the_same_version_hold_the_app_back() // one Store app failed 14 times on one PC, five from maintenance
    {
        var streak = RepeatFailures.Find([H(1, "Failed"), H(2, "Failed"), H(3, "Failed")], "2.0", Now);
        Assert.NotNull(streak);
        Assert.Equal(3, streak!.Count);
        Assert.Equal(Now.AddDays(-1).AddDays(RepeatFailures.HoldDays), streak.HeldUntil);
        Assert.Contains("Failed 3 times in a row", streak.Explain());
        Assert.Contains("0x80073D28", streak.Explain());
    }

    [Fact]
    public void Two_failures_are_not_enough()
        => Assert.Null(RepeatFailures.Find([H(1, "Failed"), H(2, "Failed")], "2.0", Now));

    [Fact]
    public void A_success_ends_the_streak()
        => Assert.Null(RepeatFailures.Find([H(1, "Failed"), H(2, "Failed"), H(3, "Succeeded"), H(4, "Failed"), H(5, "Failed")], "2.0", Now));

    [Fact]
    public void A_newer_version_is_tried_again()
    {
        // The three failures were for 2.0; 2.1 is out now.
        Assert.Null(RepeatFailures.Find([H(1, "Failed"), H(2, "Failed"), H(3, "Failed")], "2.1", Now));
        // But failures for the same version before an older-version one still count only until the version changes.
        Assert.Null(RepeatFailures.Find([H(1, "Failed", "2.1"), H(2, "Failed", "2.0"), H(3, "Failed", "2.0")], "2.1", Now));
    }

    [Fact]
    public void Skips_dry_runs_and_cancels_do_not_break_or_add_to_the_streak()
    {
        var streak = RepeatFailures.Find([H(1, "Skipped"), H(1, "Failed"), H(2, "DryRun"), H(2, "Failed"), H(3, "Cancelled"), H(3, "Failed")], "2.0", Now);
        Assert.Equal(3, streak!.Count);
        Assert.Null(RepeatFailures.Find([H(1, "Skipped"), H(2, "DryRun"), H(3, "Cancelled")], "2.0", Now));
    }

    [Fact]
    public void Only_update_rows_count_and_NotFound_counts_as_a_failure()
    {
        Assert.Null(RepeatFailures.Find([H(1, "Failed", kind: "uninstall"), H(2, "Failed", kind: "uninstall"), H(3, "Failed", kind: "uninstall")], "2.0", Now));
        Assert.NotNull(RepeatFailures.Find([H(1, "NotFound"), H(2, "Failed"), H(3, "Failed")], "2.0", Now));
    }

    [Fact]
    public void After_two_weeks_it_is_tried_once_more()
        => Assert.Null(RepeatFailures.Find([H(15, "Failed"), H(16, "Failed"), H(17, "Failed")], "2.0", Now));

    [Fact]
    public void The_origin_tag_is_left_out_of_the_explanation()
    {
        var streak = RepeatFailures.Find([H(1, "Failed", msg: "The installer failed with exit code 0. (Scheduled maintenance)"), H(2, "Failed"), H(3, "Failed")], "2.0", Now)!;
        Assert.Equal("The installer failed with exit code 0.", streak.Message);
        Assert.DoesNotContain("Scheduled", streak.Explain());
    }

    [Fact]
    public void Reads_the_real_database_by_the_candidates_key()
    {
        var path = Path.Combine(Path.GetTempPath(), $"cars-test-{Guid.NewGuid():N}.db");
        try
        {
            var db = new CarsDb(path);
            foreach (var d in new[] { 1, 2, 3 }) db.AddHistory(H(d, "Failed"));
            var c = new UpdateCandidate { Key = "winget:Contoso.StoreApp", Source = UpdateSource.Winget, Title = "Contoso", AvailableVersion = "2.0" };
            Assert.NotNull(RepeatFailures.Find(db, c, Now));
            Assert.Null(RepeatFailures.Find(db, new UpdateCandidate { Key = "winget:Other", Source = UpdateSource.Winget, Title = "Other", AvailableVersion = "2.0" }, Now));
        }
        finally { foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(path) + "*")) File.Delete(f); }
    }
}

public class WingetSourceRepairTests
{
    [Theory]
    [InlineData(unchecked((int)0x8A15000F), "")]
    [InlineData(1, "Failed when opening source(s); try the 'source reset' command if the problem persists.")]
    [InlineData(1, "Failed to open the predefined source.")]
    [InlineData(1, "The source data is missing")]
    public void Recognises_a_damaged_catalog(int exit, string line)
        => Assert.True(WingetErrorMap.IsSourceProblem(exit, [line]));

    [Theory]
    [InlineData(unchecked((int)0x80073D28), "Installer failed with exit code: 0x80073d28")]
    [InlineData(unchecked((int)0x8A150107), "No network connection.")]
    [InlineData(unchecked((int)0x8A15002B), "No newer package versions are available")]
    public void Other_failures_are_not_a_catalog_problem(int exit, string line)
        => Assert.False(WingetErrorMap.IsSourceProblem(exit, [line]));

    [Fact]
    public void Unknown_exit_with_the_source_wording_is_explained_as_a_catalog_problem()
    {
        var o = WingetErrorMap.Interpret(1, ["Failed when opening source(s); try the 'source reset' command if the problem persists."]);
        Assert.Equal(WingetFailure.SourceBroken, o.Failure);
        Assert.Contains("winget source update", o.Message);
    }
}
