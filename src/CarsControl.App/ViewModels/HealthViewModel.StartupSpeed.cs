using System.Globalization;
using CarsControl.App.Services;
using CarsControl.Contracts;
using CarsControl.Core.Data;
using CarsControl.Core.Elevation;
using CarsControl.Core.Health;
using CarsControl.Core.Startup;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CarsControl.App.ViewModels;

/// <summary>Health › Sleep &amp; boot: the startup speed summary and "don't start with Windows" on slow apps.</summary>
public sealed partial class HealthViewModel
{
    private const string SpeedChangeKey = "startup_speed_change";

    [ObservableProperty] private string _startupSpeedText = "";

    private void FillStartupSpeed()
    {
        SlowItemRows.Clear();
        if (_boot is null) { StartupSpeedText = ""; return; }
        var entries = StartupReader.ReadRunAndFolders().ToList();
        foreach (var i in _boot.SlowItems) SlowItemRows.Add(new SlowItemRow(i.Kind, i.Name, Seconds(i.Cost), StartupSpeed.Match(i, entries)));

        if (StartupSpeed.Typical(_boot.Boots) is not { } typical) { StartupSpeedText = ""; return; }
        var text = $"A typical start-up takes {Seconds(typical)} (middle of the last {Math.Min(StartupSpeed.Window, _boot.Boots.Count)}).";
        if (DateTime.TryParse(_db.GetSetting(SpeedChangeKey), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var changed))
            text += StartupSpeed.Compare(_boot.Boots, changed) is { } c
                ? $" Since your change on {changed:d MMM}: {Seconds(c.After)} over {c.AfterCount} start-up{(c.AfterCount == 1 ? "" : "s")}, was {Seconds(c.Before)}."
                : $" You changed what starts on {changed:d MMM}; restart, then read the times again to compare.";
        StartupSpeedText = text;
    }

    /// <summary>Switches a slow app's start-up entry off, or back on. Same switch as Task Manager and Apps › Startup.</summary>
    [RelayCommand]
    private async Task ToggleSlowStartupAsync(SlowItemRow? row)
    {
        if (row?.Entry is not { } item) return;
        var on = !item.Enabled;
        try
        {
            if (item.Scope == StartupScope.You)
            {
                if (!StartupWriter.TrySetYours(item, on)) { SetBanner($"{item.Name} can't be changed from here.", NoticeKind.Warning); return; }
            }
            else
            {
                if (StartupId.Parse(item.Id) is not { } id) return;
                var where = id.Kind == "folder" ? "folder" : id.Where == "HKLM32" ? "run32" : "run";
                var r = await AdminAsync(new StartupEntryOp(where, id.Name, on));
                if (r is null) return;
                if (!r.Ok) { SetBanner(r.Message ?? "Windows refused.", NoticeKind.Warning); return; }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            SetBanner("Windows refused the change: " + ex.Message, NoticeKind.Warning);
            return;
        }

        var what = on ? "Started with Windows again" : "Stopped starting with Windows";
        _db.SetSetting(SpeedChangeKey, DateTime.Now.ToString("o", CultureInfo.InvariantCulture));
        _db.AddHistory(new HistoryEntry(0, DateTime.Now, DateTime.Now, "startup", item.Id, item.Name, "Startup speed", null, null, item.Scope != StartupScope.You, "Succeeded", 0, what, null));
        SetBanner(on ? $"{item.Name} will start with Windows." : $"{item.Name} won't start with Windows. Undo it with the same button.", NoticeKind.Success);
        FillStartupSpeed();
    }
}
