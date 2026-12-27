using CarsControl.Core.Settings;

namespace CarsControl.Core.Alerts;

/// <summary>The kinds of desktop notification that can wait for the daily summary. Things you need right now
/// (a restart countdown, "safe to unplug") are not here: they always show.</summary>
public enum ToastKind { Approvals, Updates, AppUpdate, Maintenance }

public enum ToastAction { Show, Hold, Drop }

/// <summary>One waiting notification. A newer one of the same kind replaces the old one, so the summary
/// always describes how things are now.</summary>
public sealed record PendingToast(ToastKind Kind, string Headline, string? Detail, string Page, DateTime At);

/// <summary>What the daily summary toast says.</summary>
public sealed record DigestText(string Title, IReadOnlyList<string> Lines, string Page, bool CanApprove);

/// <summary>
/// "How chatty" for desktop notifications. Quiet drops everything non-urgent (Home still lists it), Normal
/// collects it into one summary a day, Everything shows each as it happens unless it's quiet hours or a game
/// is running (then it waits and arrives as one summary).
/// </summary>
public static class ToastPolicy
{
    public static ToastAction Decide(ChatLevel level, bool quietNow, bool gameOn) => level switch
    {
        ChatLevel.Quiet => ToastAction.Drop,
        ChatLevel.Everything => quietNow || gameOn ? ToastAction.Hold : ToastAction.Show,
        _ => ToastAction.Hold,
    };

    /// <summary>Whether the waiting notifications should appear now as one summary.</summary>
    public static bool DigestDue(ChatLevel level, DateTime now, DateTime? lastDigest, TimeSpan digestAt,
        bool quietNow, bool gameOn, bool userPresent, int pending)
    {
        if (pending == 0 || level == ChatLevel.Quiet || quietNow || gameOn || !userPresent) return false;
        if (level == ChatLevel.Everything) return true; // held ones just wait for a calm moment
        if (lastDigest?.Date == now.Date) return false; // one a day
        return now.TimeOfDay >= digestAt;
    }

    /// <summary>One item keeps its own wording; several become a short list, most urgent first.</summary>
    public static DigestText? Build(IReadOnlyList<PendingToast> items)
    {
        if (items.Count == 0) return null;
        var ordered = items.OrderBy(i => i.Kind).ToList();
        var canApprove = ordered.Any(i => i.Kind == ToastKind.Approvals);
        var page = ordered[0].Page;
        if (ordered.Count == 1)
            return new DigestText(ordered[0].Headline, ordered[0].Detail is { Length: > 0 } d ? [d] : [], page, canApprove);
        var lines = ordered.Take(3).Select(i => i.Headline).ToList();
        if (ordered.Count > 3) lines.Add($"and {ordered.Count - 3} more");
        return new DigestText("C.A.R.S. Control: a few things for you", lines, page, canApprove);
    }
}
