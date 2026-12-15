using NexWinLinq.Core;
using System.Diagnostics;

namespace NexWinLinq.Background;

/// <summary>
/// Coordinates the GUI and the background runner so that only one of them drives
/// the single Matrix900 HID device at a time.
///
/// The runner owns a named mutex while it runs and listens on a named event. A GUI
/// that starts while the runner is in the tray sets the event; the runner then
/// saves its session, releases the device and the mutex, and exits — and the GUI,
/// which waits on the mutex, continues from that session.
/// </summary>
public static class InstanceCoordinator
{
    public const string RunnerMutexName = "Local\\" + AppInfo.Id + ".BackgroundRunner";
    public const string HandoffEventName = "Local\\" + AppInfo.Id + ".BackgroundRunner.Handoff";

    /// <summary>
    /// GUI side: if a background runner is active, ask it to hand over and wait
    /// until it has let go of the device. Returns true when a runner was running.
    /// </summary>
    public static bool TakeOverFromRunner(TimeSpan timeout)
    {
        if (!Mutex.TryOpenExisting(RunnerMutexName, out var mutex)) return false;
        using (mutex)
        {
            if (EventWaitHandle.TryOpenExisting(HandoffEventName, out var handoff))
                using (handoff) handoff.Set();

            bool owned;
            try { owned = mutex.WaitOne(timeout); }
            catch (AbandonedMutexException) { owned = true; }   // runner died holding it — still ours now
            if (owned) mutex.ReleaseMutex();
            return true;
        }
    }
}

/// <summary>Starts another instance of this application with the given arguments.</summary>
public static class SelfLauncher
{
    /// <summary>
    /// The program and arguments that run this application again. When hosted by
    /// <c>dotnet app.dll</c> (development) that is the host plus the app's dll.
    /// </summary>
    public static (string FileName, IReadOnlyList<string> Arguments)? Invocation(params string[] args)
    {
        string? exe = Environment.ProcessPath;
        if (exe is null) return null;
        var list = new List<string>();
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            list.Add(System.Reflection.Assembly.GetEntryAssembly()!.Location);
        list.AddRange(args);
        return (exe, list);
    }

    /// <summary>The same invocation as one command line (for the Run registry key).</summary>
    public static string? CommandLine(params string[] args)
        => Invocation(args) is { } inv
            ? string.Join(" ", new[] { inv.FileName }.Concat(inv.Arguments).Select(Quote))
            : null;

    public static bool TryStart(params string[] args)
    {
        try
        {
            if (Invocation(args) is not { } inv) return false;
            var psi = new ProcessStartInfo(inv.FileName) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
            foreach (var a in inv.Arguments) psi.ArgumentList.Add(a);
            return Process.Start(psi) is not null;
        }
        catch { return false; }
    }

    private static string Quote(string s) => s.Contains(' ') || s.Contains('"') ? $"\"{s.Replace("\"", "\\\"")}\"" : s;
}

/// <summary>
/// "開機時自動在背景執行": a per-user Run entry that starts the tray runner at sign-in,
/// so the strip shows the last scene again after a reboot without opening the window.
/// </summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = AppInfo.Name;

    /// <summary>Run-entry name used before the rename; removed whenever the entry is applied.</summary>
    private const string LegacyValueName = "NexWinLinq";

    public static bool IsRegistered()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
        catch { return false; }
    }

    /// <summary>Add (pointing at this executable) or remove the Run entry. Returns false if the registry refused.</summary>
    public static bool Apply(bool enabled)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (key.GetValue(LegacyValueName) is not null)
                key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
            if (enabled)
            {
                string? command = SelfLauncher.CommandLine(BackgroundHost.Argument);
                if (command is null) return false;
                if (!string.Equals(key.GetValue(ValueName) as string, command, StringComparison.Ordinal))
                    key.SetValue(ValueName, command);
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch { return false; }
    }

    // Task Manager's 啟動應用程式 tab keeps its own on/off per Run entry: a 12-byte value whose
    // first byte is odd when the user disabled it there. No value means enabled.
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>The entry exists but Task Manager has it turned off, so Windows will skip it.</summary>
    public static bool IsDisabledByWindows()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return key?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) == 1;
        }
        catch { return false; }
    }

    /// <summary>The start-up option is in effect: the entry is there and Task Manager has not turned it off.</summary>
    public static bool IsActive() => IsRegistered() && !IsDisabledByWindows();

    /// <summary>
    /// The user flipped the option in this program (settings window or tray menu): apply it and,
    /// when turning it on, clear a Task Manager "disabled" mark so it really runs at the next sign-in.
    /// Plain <see cref="Apply"/> (run at every start) leaves Task Manager's choice alone.
    /// </summary>
    public static bool SetByUser(bool enabled)
    {
        if (!Apply(enabled)) return false;
        if (!enabled) return true;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            if (key?.GetValue(ValueName) is not null) key.DeleteValue(ValueName, throwOnMissingValue: false);
            return true;
        }
        catch { return false; }
    }
}
