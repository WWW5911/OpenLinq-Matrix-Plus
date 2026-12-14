using NexWinLinq.Core;
using System.Runtime.InteropServices;
using static NexWinLinq.Background.NativeMethods;

namespace NexWinLinq.Background;

/// <summary>One entry in the tray's right-click menu; with <see cref="Children"/> it opens a submenu.</summary>
public sealed record TrayMenuItem(int Id, string Text, bool Enabled = true, bool Checked = false,
    IReadOnlyList<TrayMenuItem>? Children = null)
{
    public static readonly TrayMenuItem Separator = new(0, "");
    public bool IsSeparator => Id == 0 && Text.Length == 0 && Children is null;
}

/// <summary>
/// A notification-area (tray) icon backed by a hidden Win32 window and message
/// loop — no UI framework, so it costs almost nothing. All members except
/// <see cref="PostExternal"/> must be used on the thread that created it.
/// </summary>
internal sealed class TrayWindow : IDisposable
{
    private const uint WM_TRAY = WM_APP + 1;
    private const uint WM_EXTERNAL = WM_APP + 2;
    private const string ClassName = AppInfo.Id + ".BackgroundRunner.Tray";

    private readonly WndProc _wndProc;   // held so the GC cannot collect the callback
    private readonly IntPtr _hInstance;
    private readonly uint _taskbarCreated;
    private readonly IntPtr _icon;
    private readonly Func<IReadOnlyList<TrayMenuItem>> _menu;
    private readonly Action<int> _onCommand;
    private readonly Action _onLeftClick;
    private readonly Action<int> _onExternal;
    private readonly Action _onSessionEnding;

    private IntPtr _hwnd;
    private string _tooltip;
    private bool _iconShown;

    public TrayWindow(string tooltip, Func<IReadOnlyList<TrayMenuItem>> menu, Action<int> onCommand,
        Action onLeftClick, Action<int> onExternal, Action onSessionEnding)
    {
        _tooltip = Clip(tooltip, 127);
        _menu = menu;
        _onCommand = onCommand;
        _onLeftClick = onLeftClick;
        _onExternal = onExternal;
        _onSessionEnding = onSessionEnding;
        _wndProc = WindowProc;
        _hInstance = GetModuleHandle(null);
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");

        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = _hInstance,
            lpszClassName = ClassName,
        };
        RegisterClassEx(ref wc);   // a second registration in-process just fails harmlessly

        // A never-shown top-level window: unlike message-only windows it can take
        // the foreground, which TrackPopupMenu needs to dismiss correctly.
        _hwnd = CreateWindowEx(0, ClassName, AppInfo.Name + " background", 0, 0, 0, 0, 0,
            IntPtr.Zero, IntPtr.Zero, _hInstance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException($"CreateWindowEx failed ({Marshal.GetLastWin32Error()}).");

        int iconSize = Math.Max(16, GetSystemMetrics(SM_CXSMICON));
        _icon = BlossomIconFactory.CreateHIcon(iconSize);
        AddIcon();
    }

    /// <summary>Pump messages until the window is destroyed.</summary>
    public void Run()
    {
        while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
    }

    /// <summary>Thread-safe: deliver a request to the window thread (handled by onExternal).</summary>
    public void PostExternal(int code) => PostMessage(_hwnd, WM_EXTERNAL, (IntPtr)code, IntPtr.Zero);

    /// <summary>Remove the icon and end the message loop.</summary>
    public void Close()
    {
        if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
    }

    public void SetTooltip(string text)
    {
        _tooltip = Clip(text, 127);
        var data = NewData(NIF_TIP);
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    public void ShowBalloon(string title, string text)
    {
        var data = NewData(NIF_INFO);
        data.szInfoTitle = Clip(title, 63);
        data.szInfo = Clip(text, 255);
        data.dwInfoFlags = NIIF_INFO | NIIF_NOSOUND;
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    // ---- window procedure -------------------------------------------------

    private IntPtr WindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (msg == WM_TRAY)
            {
                uint mouse = (uint)(lParam.ToInt64() & 0xFFFF);
                if (mouse == WM_LBUTTONUP) _onLeftClick();
                else if (mouse == WM_RBUTTONUP) ShowMenu();
                return IntPtr.Zero;
            }
            if (msg == WM_EXTERNAL) { _onExternal((int)wParam); return IntPtr.Zero; }
            if (msg == _taskbarCreated) { _iconShown = false; AddIcon(); return IntPtr.Zero; } // Explorer restarted
            switch (msg)
            {
                case WM_QUERYENDSESSION:
                    return (IntPtr)1;                       // allow logoff/shutdown
                case WM_ENDSESSION:
                    if (wParam != IntPtr.Zero) _onSessionEnding();
                    return IntPtr.Zero;
                case WM_CLOSE:
                    DestroyWindow(hWnd);
                    return IntPtr.Zero;
                case WM_DESTROY:
                    RemoveIcon();
                    _hwnd = IntPtr.Zero;
                    PostQuitMessage(0);
                    return IntPtr.Zero;
            }
        }
        catch { /* an exception must never unwind through native code */ }
        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void ShowMenu()
    {
        IntPtr menu = CreatePopupMenu();
        try
        {
            Fill(menu, _menu());
            GetCursorPos(out var pt);
            SetForegroundWindow(_hwnd);   // required so the menu closes when clicking elsewhere
            int command = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_NONOTIFY,
                pt.X, pt.Y, 0, _hwnd, IntPtr.Zero);
            PostMessage(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);
            if (command != 0) _onCommand(command);
        }
        finally { DestroyMenu(menu); }   // also destroys attached submenus
    }

    private static void Fill(IntPtr menu, IReadOnlyList<TrayMenuItem> items)
    {
        foreach (var item in items)
        {
            if (item.IsSeparator)
            {
                AppendMenu(menu, MF_SEPARATOR, UIntPtr.Zero, null);
            }
            else if (item.Children is { } children)
            {
                IntPtr sub = CreatePopupMenu();
                Fill(sub, children);
                AppendMenu(menu, MF_POPUP | (item.Enabled ? 0 : MF_GRAYED), (UIntPtr)(ulong)sub, item.Text);
            }
            else
            {
                uint flags = MF_STRING | (item.Enabled ? 0 : MF_GRAYED) | (item.Checked ? MF_CHECKED : 0);
                AppendMenu(menu, flags, (UIntPtr)(uint)item.Id, item.Text);
            }
        }
    }

    // ---- icon -------------------------------------------------------------

    private NOTIFYICONDATA NewData(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
        hWnd = _hwnd,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = WM_TRAY,
        hIcon = _icon,
        szTip = _tooltip,
        szInfo = "",
        szInfoTitle = "",
    };

    private void AddIcon()
    {
        if (_iconShown) return;
        var data = NewData(NIF_MESSAGE | NIF_ICON | NIF_TIP);
        _iconShown = Shell_NotifyIcon(NIM_ADD, ref data);
    }

    private void RemoveIcon()
    {
        if (!_iconShown) return;
        var data = NewData(0);
        Shell_NotifyIcon(NIM_DELETE, ref data);
        _iconShown = false;
    }

    private static string Clip(string s, int max) => s.Length <= max ? s : s[..max];

    public void Dispose()
    {
        Close();
        if (_icon != IntPtr.Zero) DestroyIcon(_icon);
        UnregisterClass(ClassName, _hInstance);
    }
}
