using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexWinLinq.Mcp;
using NexWinLinq.Core.Localization;

namespace NexWinLinq.App.ViewModels;

/// <summary>
/// The AI 設計 window: allow an AI assistant to control the strip, connect Claude Desktop or
/// Claude Code (or any MCP client) to this app, and see what the AI last did.
/// </summary>
public partial class AiViewModel : ObservableObject, IDisposable
{
    private readonly MainViewModel _main;
    private readonly string _exe;
    private readonly bool _sandbox;

    /// <summary>Set by the window: put text on the clipboard.</summary>
    public Func<string, Task>? CopyText { get; set; }

    public AiViewModel(MainViewModel main, string? exe = null)
    {
        _main = main;
        _sandbox = main.IsSandboxed;
        _exe = exe ?? McpSetup.Executable;
        ClaudeCodeCommand = McpSetup.ClaudeCodeCommand(_exe);
        ConfigJson = McpSetup.ConfigJson(_exe);
        Examples = new[]
        {
            new AiExample(L.T("Ai.Example1"), this),
            new AiExample(L.T("Ai.Example2"), this),
            new AiExample(L.T("Ai.Example3"), this),
        };
        _main.PropertyChanged += OnMainChanged;
        RefreshDesktopState();
    }

    public bool AllowAiControl
    {
        get => _main.AllowAiControl;
        set { _main.AllowAiControl = value; OnPropertyChanged(); }
    }

    public string ClaudeCodeCommand { get; }
    public string ConfigJson { get; }
    public IReadOnlyList<AiExample> Examples { get; }

    public string Activity => _main.AiActivity ?? L.T("Ai.NoActivity");

    [ObservableProperty] private string _desktopState = "";
    [ObservableProperty] private bool _canAddToDesktop;
    [ObservableProperty] private string? _copied;

    private void RefreshDesktopState()
    {
        var state = _sandbox ? ClaudeDesktopConfig.State.NotAdded : ClaudeDesktopConfig.Check(_exe);
        DesktopState = state switch
        {
            ClaudeDesktopConfig.State.NotInstalled => L.T("Ai.DesktopNotInstalled"),
            ClaudeDesktopConfig.State.Added => L.T("Ai.DesktopAdded"),
            ClaudeDesktopConfig.State.AddedForAnotherCopy => L.T("Ai.DesktopOtherCopy"),
            _ => L.T("Ai.DesktopNotAdded"),
        };
        CanAddToDesktop = state != ClaudeDesktopConfig.State.NotInstalled;
    }

    [RelayCommand]
    private void AddToClaudeDesktop()
    {
        if (_sandbox) return;
        try
        {
            ClaudeDesktopConfig.Add(_exe);
            RefreshDesktopState();
            DesktopState = L.T("Ai.DesktopJustAdded");
        }
        catch (Exception ex) { DesktopState = L.F("Ai.DesktopFailed", ex.Message); }
    }

    [RelayCommand]
    private Task CopyClaudeCode() => Copy(ClaudeCodeCommand);

    [RelayCommand]
    private Task CopyConfigJson() => Copy(ConfigJson);

    internal async Task Copy(string text)
    {
        if (CopyText is null) return;
        await CopyText(text);
        Copied = L.T("Ai.Copied");
    }

    private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.AiActivity)) OnPropertyChanged(nameof(Activity));
        if (e.PropertyName == nameof(MainViewModel.AllowAiControl)) OnPropertyChanged(nameof(AllowAiControl));
    }

    public void Dispose() => _main.PropertyChanged -= OnMainChanged;
}

/// <summary>A sentence to say to the AI, with a button that copies it.</summary>
public sealed partial class AiExample
{
    private readonly AiViewModel _owner;

    public AiExample(string text, AiViewModel owner) { Text = text; _owner = owner; }

    public string Text { get; }

    [RelayCommand]
    private Task Copy() => _owner.Copy(Text);
}
