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
    public const string RunnerMutexName = @"Local\NexWinLinq.BackgroundRunner";
    public const string HandoffEventName = @"Local\NexWinLinq.BackgroundRunner.Handoff";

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
    public static bool TryStart(params string[] args)
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (exe is null) return false;

            var psi = new ProcessStartInfo { UseShellExecute = false };
            // When hosted by `dotnet app.dll` (development), relaunch through the same host.
            if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                psi.FileName = exe;
                psi.ArgumentList.Add(System.Reflection.Assembly.GetEntryAssembly()!.Location);
            }
            else psi.FileName = exe;

            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.WorkingDirectory = AppContext.BaseDirectory;
            return Process.Start(psi) is not null;
        }
        catch { return false; }
    }
}
