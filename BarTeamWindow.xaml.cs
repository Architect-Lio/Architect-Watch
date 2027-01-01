using System.Windows;
using System.Windows.Media;

namespace Architect;

/// <summary>
/// Der Einsatztrupp an der Ingame-Leiste. Ein eigenes Fenster, damit sich die Leiste nicht verschiebt, wenn die Liste
/// auf- oder zuklappt. Mausklicks gehen immer hindurch.
/// </summary>
public partial class BarTeamWindow : Window
{
    private const int OneColumn = 6, MaxRows = 12;
    private const double Gap = 4;

    private readonly BarWindow _bar;
    private List<ClearRow> _rows = [];
    private double _scale = 1;

    public BarTeamWindow(BarWindow bar)
    {
        InitializeComponent();
        _bar = bar;
        SourceInitialized += (_, _) => BarWindow.LetClicksThrough(this);
        Panel.SizeChanged += (_, _) => Fit();
        SizeChanged += (_, _) => Place();
    }

    /// <summary>Farben und Schrift wie in der Leiste.</summary>
    public void CopyLook()
    {
        foreach (var brush in new[] { "PanelBrush", "TextBrush" }) Resources[brush] = _bar.Resources[brush];
        FontFamily = _bar.FontFamily;
    }

    public void Update(List<ClearRow> rows)
    {
        Opacity = _bar.Opacity;
        if (rows.SequenceEqual(_rows)) return;
        _rows = rows;
        List.Tag = rows.Count > OneColumn ? 2 : 1;
        List.ItemsSource = rows.Take(MaxRows).ToList();
    }

    public void Fit()
    {
        var scale = Screens.Fit(_bar.ShownScale, Panel.RenderSize, _bar.Screen.Size);
        if (Math.Abs(scale - _scale) < 0.001) return;
        _scale = scale;
        Panel.LayoutTransform = new ScaleTransform(scale, scale);
    }

    /// <summary>Unter der Leiste, wenn sie oben sitzt, sonst darüber. Ist dort kein Platz, auf die andere Seite.</summary>
    public void Place()
    {
        var screen = _bar.Screen;
        var above = _bar.Top - Gap - ActualHeight;
        var below = _bar.Top + _bar.ActualHeight + Gap;
        var fitsAbove = above >= screen.Top;
        var fitsBelow = below + ActualHeight <= screen.Bottom;
        var top = _bar.AtBottom ? fitsAbove || !fitsBelow ? above : below : fitsBelow || !fitsAbove ? below : above;
        var left = _bar.Side switch
        {
            "Links" => _bar.Left,
            "Rechts" => _bar.Left + _bar.ActualWidth - ActualWidth,
            _ => _bar.Left + (_bar.ActualWidth - ActualWidth) / 2,
        };
        Left = Screens.Inside(left, ActualWidth, screen.Left, screen.Width);
        Top = Screens.Inside(top, ActualHeight, screen.Top, screen.Height);
    }
}
