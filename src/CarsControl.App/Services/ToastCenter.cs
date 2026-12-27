using System.Globalization;
using System.Text.Json;
using System.Windows.Threading;
using CarsControl.Core.Alerts;
using CarsControl.Core.Data;
using CarsControl.Core.Maintenance;
using CarsControl.Core.Settings;

namespace CarsControl.App.Services;

/// <summary>
/// The one gate every non-urgent desktop notification goes through (Settings › Notifications). Depending on
/// "How chatty" it shows the toast now, keeps it for the daily summary, or drops it (Home still lists it).
/// Waiting items are kept in cars.db so a restart doesn't lose them; a newer item of the same kind replaces
/// the old one, and <see cref="Withdraw"/> removes one that's no longer true (updates installed, items approved).
/// </summary>
public sealed class ToastCenter
{
    private const string PendingKey = "toast_pending_v1";
    private const string LastDigestKey = "toast_last_digest";

    private readonly AppSettings _settings;
    private readonly CarsDb _db;
    private readonly GameMode _game;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly Dictionary<ToastKind, PendingToast> _pending = new();

    public ToastCenter(AppSettings settings, CarsDb db, GameMode game)
    {
        _settings = settings;
        _db = db;
        _game = game;
        try
        {
            if (_db.GetSetting(PendingKey) is { Length: > 0 } json)
                foreach (var p in JsonSerializer.Deserialize<List<PendingToast>>(json) ?? []) _pending[p.Kind] = p;
        }
        catch (JsonException)
        {
            _pending.Clear();
        }
        _timer.Tick += (_, _) => Flush();
    }

    public int PendingCount => _pending.Count;

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();

    private CarsSettings S => _settings.Store.Current;

    private bool QuietNow => AlertPolicy.InQuietHours(S.Alerts, DateTime.Now);

    /// <summary>Show it now (<paramref name="showNow"/> keeps the toast's own buttons), keep it for the summary, or drop it.</summary>
    public void Post(PendingToast toast, Action showNow) => Platform.OnUiThread(() => PostCore(toast, showNow));

    private void PostCore(PendingToast toast, Action showNow)
    {
        switch (ToastPolicy.Decide(S.Notify.Level, QuietNow, _game.IsOn))
        {
            case ToastAction.Show:
                _pending.Remove(toast.Kind);
                SavePending();
                showNow();
                break;
            case ToastAction.Hold:
                _pending[toast.Kind] = toast;
                SavePending();
                break;
            default:
                _pending.Remove(toast.Kind);
                SavePending();
                break;
        }
    }

    /// <summary>What it announced is no longer true (the updates were installed, the items approved).</summary>
    public void Withdraw(ToastKind kind) => Platform.OnUiThread(() =>
    {
        if (_pending.Remove(kind)) SavePending();
    });


    public void Flush()
    {
        if (_pending.Count == 0) return;
        if (S.Notify.Level == ChatLevel.Quiet)
        {
            _pending.Clear(); // switched to Quiet: what was held is no longer wanted
            SavePending();
            return;
        }
        var digestAt = MaintenanceSchedule.TryParseTime(S.Notify.DigestTime, out var t) ? t : TimeSpan.FromHours(9);
        if (!ToastPolicy.DigestDue(S.Notify.Level, DateTime.Now, LastDigest, digestAt, QuietNow, _game.IsOn,
                UserIdle.Current < TimeSpan.FromMinutes(1), _pending.Count)) return;
        if (ToastPolicy.Build(_pending.Values.ToList()) is not { } text) return;
        _pending.Clear();
        SavePending();
        _db.SetSetting(LastDigestKey, DateTime.Now.ToString("o", CultureInfo.InvariantCulture));
        Notifier.Digest(text);
    }

    private DateTime? LastDigest =>
        DateTime.TryParse(_db.GetSetting(LastDigestKey), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : null;

    private void SavePending() => _db.SetSetting(PendingKey, JsonSerializer.Serialize(_pending.Values.ToList()));
}
