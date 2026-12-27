using System.Text.RegularExpressions;

namespace CarsControl.Core.Winget;

public enum WingetFailure
{
    None,
    NotFoundForAccount,   // installed only for another account (elevated run can't see your per-user app)
    NotApplicable,        // "phantom" update: winget sees one, but no installer applies
    NoApplicableInstaller, // install: nothing fits this scope (e.g. no per-user installer)
    HashMismatch,         // winget's manifest is stale
    SourceBroken,
    AppInUse,
    InstallerFailed,
    InstallInProgress,
    DiskFull,
    NoNetwork,
    MsixFailed,
    Terminated,
    RebootRequired,
    Unknown,
}

public sealed record WingetOutcome(WingetFailure Failure, string Message, bool RebootRequired = false, int? InstallerExitCode = null)
{
    public bool Ok => Failure is WingetFailure.None or WingetFailure.RebootRequired;
}

/// <summary>Turns winget exit codes into plain English. The codes and wording come from the failures
/// seen in UniGetUI's history on this PC (2026-07-31 to 2026-10-11) plus winget's documented installer codes.</summary>
public static partial class WingetErrorMap
{
    public static WingetOutcome Interpret(int exitCode, IReadOnlyList<string> output)
    {
        var text = string.Join("\n", output);
        int? installerCode = InstallerExit().Match(text) is { Success: true } m ? ParseCode(m.Groups[1].Value) : null;

        var code = unchecked((uint)exitCode);
        // The app updated itself (or another tool did) after the check: winget exits 0x8A15002B with
        // "No newer package versions are available". That's up to date, not a failure.
        if (text.Contains("No newer package versions are available", StringComparison.OrdinalIgnoreCase)
            || text.Contains("No available upgrade found", StringComparison.OrdinalIgnoreCase))
            return new(WingetFailure.None, "Already up to date");
        return code switch
        {
            0 => new(WingetFailure.None, "Updated"),
            0x8A150014 => new(WingetFailure.NotFoundForAccount, "Not installed for this account — it's a per-user app, so it has to update as you, not as admin."),
            0x8A150010 => new(WingetFailure.NoApplicableInstaller, "This app has no installer that fits that choice (many apps only install for every user of the PC)."),
            0x8A15002B => new(WingetFailure.NotApplicable, "winget lists an update but no installer applies (version mismatch). Skipping this version is usually right."),
            0x8A150011 => new(WingetFailure.HashMismatch, "The download doesn't match winget's manifest — winget's catalog is out of date for this app. Try again in a day or two."),
            0x8A15000F => new(WingetFailure.SourceBroken, "winget's source data is missing for the admin account. Sign in to the admin account once and run `winget source update`."),
            0x8A150101 or 0x8A150103 => new(WingetFailure.AppInUse, "The app (or one of its files) is in use. Close it and try again."),
            0x8A150102 => new(WingetFailure.InstallInProgress, "Another installation is running. Try again when it finishes."),
            0x8A150105 => new(WingetFailure.DiskFull, "Not enough disk space."),
            0x8A150107 => new(WingetFailure.NoNetwork, "No network connection."),
            0x8A150109 or 0x8A15010A => new(WingetFailure.RebootRequired, "Updated — restart needed to finish.", RebootRequired: true),
            // MSIX packages register for the installing account. Elevated, that's the admin account, which isn't
            // signed in, so Windows refuses (WSL via UniGetUI, 2026-08-19 and 09-05). Same remedy as
            // 0x8A150014: run it as you.
            0x80073D19 => new(WingetFailure.NotFoundForAccount, "This package installs per-user and the admin account isn't signed in (0x80073D19) — it has to update as you."),
            // ChatGPT, 2026-11-05: Store-signed package, and winget's newer build needs admin rights to install.
            0x80073D28 => new(WingetFailure.MsixFailed, "Windows says this version needs administrator rights to install (0x80073D28). If the app came from the Microsoft Store, update it there: Microsoft Store › Library › Get updates.", InstallerExitCode: unchecked((int)0x80073D28)),
            0x80073CF9 => new(WingetFailure.MsixFailed, "The package install failed. This app should be updated through its own channel instead of winget."),
            0x40010004 => new(WingetFailure.Terminated, "The installer was terminated part-way (usually the app was running or closed mid-update)."),
            _ when IsSourceProblem(exitCode, output) => new(WingetFailure.SourceBroken, "winget couldn't open its app catalog. C.A.R.S. refreshes it automatically (winget source update); if this keeps happening, run that command yourself."),
            _ when installerCode is not null => InstallerFailure(installerCode.Value),
            _ when text.Contains("No installed package found", StringComparison.OrdinalIgnoreCase) => Interpret(unchecked((int)0x8A150014), []),
            _ when text.Contains("No applicable installer found", StringComparison.OrdinalIgnoreCase) => Interpret(unchecked((int)0x8A150010), []),
            _ when text.Contains("No applicable upgrade found", StringComparison.OrdinalIgnoreCase) => Interpret(unchecked((int)0x8A15002B), []),
            _ => new(WingetFailure.Unknown, $"winget exited with 0x{code:X8}."),
        };
    }

    /// <summary>True when winget's own catalog (source) is the problem, which `winget source update` usually fixes:
    /// the documented "source data is missing" exit code, or winget's wording for a source it could not open.</summary>
    public static bool IsSourceProblem(int exitCode, IReadOnlyList<string> output)
    {
        if (unchecked((uint)exitCode) == 0x8A15000F) return true;
        var text = string.Join("\n", output);
        return text.Contains("Failed when opening source", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Failed to open the predefined source", StringComparison.OrdinalIgnoreCase)
            || text.Contains("source data is missing", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>winget prints MSI/EXE codes in decimal and MSIX errors as hex ("0x80073d28").</summary>
    internal static int? ParseCode(string s)
    {
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return uint.TryParse(s.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out var h) ? unchecked((int)h) : null;
        return int.TryParse(s, out var d) ? d : null;
    }

    private static WingetOutcome InstallerFailure(int ic) => ic switch
    {
        _ when unchecked((uint)ic) == 0x80073D28 => Interpret(ic, []),
        3010 or 1641 => new(WingetFailure.RebootRequired, "Updated — restart needed to finish.", true, ic),
        1618 => new(WingetFailure.InstallInProgress, "Another installation is running (MSI 1618). Try again when it finishes.", InstallerExitCode: ic),
        1603 => new(WingetFailure.InstallerFailed, "The installer hit a fatal error (MSI 1603). Common causes: the app is running, or a restart is pending.", InstallerExitCode: ic),
        1602 or 1223 => new(WingetFailure.InstallerFailed, "The installer was cancelled.", InstallerExitCode: ic),
        < 0 => new(WingetFailure.InstallerFailed, $"The installer failed with error 0x{unchecked((uint)ic):X8}.", InstallerExitCode: ic),
        _ => new(WingetFailure.InstallerFailed, $"The installer failed with exit code {ic}.", InstallerExitCode: ic),
    };

    [GeneratedRegex(@"Installer failed with exit code:\s*(0x[0-9a-f]+|-?\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex InstallerExit();
}
