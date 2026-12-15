using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using NexWinLinq.Background;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Runtime;
using NexWinLinq.App.ViewModels;
using NexWinLinq.App.Views;
using NexWinLinq.Platform.Windows;

namespace NexWinLinq.App;

public partial class App : Application
{
    /// <summary>Set by Program when the GUI is taking over from the background runner.</summary>
    public static bool RestoreSessionOnStart { get; set; }

    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private MainWindow? _window;
    private MainViewModel? _vm;
    private ISystemMetricsProvider? _metrics;
    private bool _exiting;
    private bool _cleanedUp;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            // Every exit path is explicit: the close dialog decides what closing means.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.Exit += (_, _) => CleanUp();

            try { _metrics = new WindowsSystemMetricsProvider(); }
            catch { _metrics = NullSystemMetricsProvider.Instance; }

            _vm = new MainViewModel(_metrics);
            _vm.ExitRequested += ExitApp;        // e.g. relaunched itself with administrator rights
            _vm.RestartRequested += RestartApp;  // e.g. the interface language changed
            if (RestoreSessionOnStart && SessionStore.TryLoad() is { } session)
                _vm.RestoreSession(session);   // continue exactly where the background runner was

            // Keep the sign-in entry pointing at this executable (or remove it), per the setting.
            StartupRegistration.Apply(_vm.Settings.StartWithWindows);

            _window = new MainWindow { DataContext = _vm, Icon = AppIcon.CreateBlossom() };
            _window.Closing += OnWindowClosing;
            desktop.MainWindow = _window;
            _window.Show();
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_exiting) return;            // a real shutdown is already underway
        e.Cancel = true;                 // intercept the X button and ask what closing means
        _ = PromptCloseAsync();
    }

    private async Task PromptCloseAsync()
    {
        if (_window is null || _vm is null) return;

        // A remembered choice: act on it without asking again.
        switch (_vm.Settings.CloseAction)
        {
            case CloseAction.Background: HandOffToBackground(); return;
            case CloseAction.Exit: ExitApp(); return;
        }

        var decision = await CloseChoiceWindow.ShowAsync(_window);
        if (decision.Choice != CloseChoice.Cancel && decision.Remember)
        {
            _vm.UpdateSettings(_vm.Settings with
            {
                CloseAction = decision.Choice == CloseChoice.Background ? CloseAction.Background : CloseAction.Exit,
            });
        }
        switch (decision.Choice)
        {
            case CloseChoice.FullyClose: ExitApp(); break;
            case CloseChoice.Background: HandOffToBackground(); break;
            default: break;              // Cancel: keep the window open
        }
    }

    /// <summary>
    /// Run in the background: save what the panel is showing, release the device,
    /// start the lightweight tray runner (OpenLinqMatrixPlus.exe --background) and exit
    /// this full-UI process. The runner carries on from the saved session.
    /// </summary>
    private void HandOffToBackground()
    {
        if (_exiting || _vm is null) return;
        _exiting = true;
        try { SessionStore.Save(_vm.CaptureSession()); } catch { }
        CleanUp();                                  // stops the device worker -> HID handle closed
        SelfLauncher.TryStart(BackgroundHost.Argument);
        _desktop?.Shutdown();
    }

    /// <summary>
    /// Reopen the window (used when the interface language changes): save what the
    /// strip shows, release the device, start again from that session, exit.
    /// </summary>
    private void RestartApp()
    {
        if (_exiting || _vm is null) return;
        _exiting = true;
        try { SessionStore.Save(_vm.CaptureSession()); } catch { }
        CleanUp();                                  // HID handle closed before the new process opens it
        SelfLauncher.TryStart(BackgroundHost.RestoreArgument);
        _desktop?.Shutdown();
    }

    private void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        // Saved so a sign-in start (or the next handoff) resumes exactly this.
        try { if (_vm is not null) SessionStore.Save(_vm.CaptureSession()); } catch { }
        CleanUp();
        _desktop?.Shutdown();
    }

    private void CleanUp()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;
        try { _vm?.Shutdown(); } catch { }
        try { (_metrics as IDisposable)?.Dispose(); } catch { }
    }
}
