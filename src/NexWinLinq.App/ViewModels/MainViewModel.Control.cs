using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using NexWinLinq.Core.Localization;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.App.ViewModels;

/// <summary>
/// Requests from an AI assistant (through the MCP), answered while the window runs. The window
/// stays the only thing driving the strip: the AI's design is selected here exactly as if the
/// person had clicked its card, and the main screen says what the AI just did.
/// </summary>
public partial class MainViewModel
{
    private ControlServer? _control;

    /// <summary>The AI's latest action, for the AI 設計 window and the main screen ("21:35 放上了「海浪」").</summary>
    [ObservableProperty] private string? _aiActivity;

    private void StartControl()
    {
        if (_sandbox) return;
        _control = new ControlServer(r => Dispatcher.UIThread.InvokeAsync(() => HandleControl(r)).GetTask());
        _control.Start();
    }

    private void StopControl()
    {
        try { _control?.Dispose(); } catch { }
        _control = null;
    }

    private JsonObject HandleControl(JsonObject request)
    {
        string op = request["op"]?.GetValue<string>() ?? "";
        if (op == "status") return ControlStatus();
        if (!_settings.AllowAiControl) return ControlChannel.Fail(ControlChannel.NotAllowed);

        switch (op)
        {
            case "list":
                return ControlChannel.Ok(new JsonObject
                {
                    ["scenes"] = new JsonArray(Cards.Where(c => c.IsSceneCard).Select(c => (JsonNode)new JsonObject
                    {
                        ["title"] = c.Title, ["kind"] = c.Kind.ToString().ToLowerInvariant(), ["path"] = c.Path,
                        ["mine"] = c.IsLibraryItem,
                    }).ToArray()),
                });

            case "show":
            {
                if (!Enum.TryParse<SceneKind>(request["kind"]?.GetValue<string>(), ignoreCase: true, out var kind))
                    return ControlChannel.Fail("unknown scene kind.");
                string? path = request["path"]?.GetValue<string>();
                if (path is not null) _animations.Remove(path);            // the AI may have just rewritten this file
                RebuildCards();
                var card = Cards.FirstOrDefault(c => c.IsSceneCard && c.Kind == kind
                    && string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase));
                if (card is null) return ControlChannel.Fail("that scene is not in the app.");
                if (request["fps"] is JsonValue fv && fv.TryGetValue<double>(out var fps))
                    _selection = _selection with { AnimationFps = Math.Round(SceneCatalog.ClampAnimationFps(fps), 1) };
                if (ReferenceEquals(card, SelectedCard)) SelectedCard = null;   // play it from the start
                SelectCard(card);
                NoteAi(L.F("Ai.Showed", card.Title));
                return ControlChannel.Ok();
            }

            case "showProfile":
            {
                if (request["profile"] is not JsonObject p) return ControlChannel.Fail("'profile' is required.");
                var profile = ProfileSerializer.Deserialize(p.ToJsonString());
                profile.Validate();
                ApplyDesign(profile);
                string title = request["title"]?.GetValue<string>() ?? L.T("Scene.CustomDesign");
                PreviewTitle = L.F("Ai.DesignTitle", title);
                NoteAi(L.F("Ai.Showed", title));
                return ControlChannel.Ok();
            }

            case "brightness":
            {
                int pct = request["percent"]?.GetValue<int>() ?? 0;
                if (pct is < 1 or > 100) return ControlChannel.Fail("'percent' must be 1–100.");
                Brightness = pct;
                NoteAi(L.F("Ai.Brightness", pct));
                return ControlChannel.Ok();
            }

            default:
                return ControlChannel.Fail($"unknown request '{op}'.");
        }
    }

    private JsonObject ControlStatus()
    {
        var o = new JsonObject
        {
            ["app"] = "window",
            ["aiControlAllowed"] = _settings.AllowAiControl,
            ["stripConnected"] = _deviceAvailable,
            ["showing"] = PreviewTitle,
            ["kind"] = _customProfile is not null ? "aiOrStudioDesign" : _selection.Kind.ToString().ToLowerInvariant(),
            ["brightness"] = (int)Math.Round(Brightness),
        };
        if (_customProfile is null && _selection.Kind == SceneKind.Animation)
        {
            o["animationFps"] = _selection.AnimationFps;
            o["paused"] = _animPlayer.IsPaused;
        }
        var profile = _customProfile ?? (_selection.Kind == SceneKind.Animation ? null : _runner.Profile);
        if (profile is not null) o["profile"] = JsonNode.Parse(ProfileSerializer.Serialize(profile));
        return ControlChannel.Ok(o);
    }

    private void NoteAi(string what)
    {
        AiActivity = $"{DateTime.Now:HH:mm} · {what}";
        Notice = L.F("Ai.Notice", what);
    }

    /// <summary>Allow or stop AI control (the AI 設計 window's switch); saved at once.</summary>
    public bool AllowAiControl
    {
        get => _settings.AllowAiControl;
        set
        {
            if (_settings.AllowAiControl == value) return;
            _settings = _settings with { AllowAiControl = value };
            SaveSettings();
            OnPropertyChanged();
        }
    }
}
