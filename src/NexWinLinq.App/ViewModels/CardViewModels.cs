using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.App.ViewModels;

/// <summary>One card in the "選一個畫面" gallery.</summary>
public partial class SceneCardViewModel : ObservableObject
{
    public SceneCardViewModel(SceneKind kind, string title, string subtitle, string? path = null,
        bool isAddCard = false, bool isLibraryItem = false)
    {
        Kind = kind;
        Title = title;
        Subtitle = subtitle;
        Path = path;
        IsAddCard = isAddCard;
        IsLibraryItem = isLibraryItem;
    }

    /// <summary>One of the person's own items in "我的畫面" (can be renamed, shared, deleted).</summary>
    public bool IsLibraryItem { get; }

    public SceneKind Kind { get; }
    public string Title { get; }
    public string Subtitle { get; }

    /// <summary>The animation or design file behind the card, if any.</summary>
    public string? Path { get; }

    /// <summary>The "自己設計一個" card: opens the designer instead of showing a scene.</summary>
    public bool IsAddCard { get; }
    public bool IsSceneCard => !IsAddCard;

    [ObservableProperty] private Bitmap? _thumbnail;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>A colour swatch in the adjust panel.</summary>
public partial class SwatchViewModel : ObservableObject
{
    public SwatchViewModel(string hex, string name)
    {
        Hex = hex;
        Name = name;
        Brush = new SolidColorBrush(Color.Parse(hex));
    }

    public string Hex { get; }
    public string Name { get; }
    public IBrush Brush { get; }

    [ObservableProperty] private bool _isSelected;
}

/// <summary>One date-format choice, shown with a live sample.</summary>
public partial class DateOptionViewModel : ObservableObject
{
    private readonly System.Action<DateOptionViewModel> _onPicked;

    public DateOptionViewModel(Core.Rendering.Widgets.DateFormat format, string label, System.Action<DateOptionViewModel> onPicked)
    {
        Format = format;
        Label = label;
        _onPicked = onPicked;
    }

    public Core.Rendering.Widgets.DateFormat Format { get; }
    public string Label { get; }

    [ObservableProperty] private string _sample = "";
    [ObservableProperty] private bool _isSelected;

    partial void OnIsSelectedChanged(bool value)
    {
        if (value) _onPicked(this);
    }
}
