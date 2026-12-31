using System.Windows;
using System.Windows.Media;

namespace Architect;

/// <summary>Überträgt die Farben aus den Einstellungen auf alle Fenster.</summary>
public static class Look
{
    private const double MinContrast = 2.5;

    /// <summary>Löst eine FormatException aus, wenn eine Farbe ungültig ist.</summary>
    public static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));

    public static bool TryColor(string text, out Color color)
    {
        color = default;
        try
        {
            if (ColorConverter.ConvertFromString(text.Trim()) is not Color parsed) return false;
            color = parsed;
            return true;
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException)
        {
            return false;
        }
    }

    public static void Apply(OverlaySettings settings, FrameworkElement bar)
    {
        var background = Brush(settings.FarbeHintergrund).Color;
        background.A = 255; // nur die Leiste ist durchsichtig
        var frame = Brush(settings.FarbeRahmen);
        var text = Brush(settings.FarbeText).Color;
        var barColor = Brush(settings.BarColor).Color;

        var theme = Application.Current.Resources;
        theme["WindowBrush"] = new SolidColorBrush(background);
        theme["FrameBrush"] = frame;
        theme["TextBrush"] = new SolidColorBrush(Readable(text, background));
        bar.Resources["PanelBrush"] = new SolidColorBrush(barColor);
        bar.Resources["TextBrush"] = new SolidColorBrush(Readable(text, barColor));
    }

    /// <summary>True, wenn die Schrift auf dem Grund zu erkennen ist. Durchsichtigkeit zählt nicht.</summary>
    public static bool IsReadable(Color text, Color background) => Contrast(text, background) >= MinContrast;

    /// <summary>Die gewünschte Farbe, oder Schwarz oder Weiß, damit man die Einstellungen immer noch lesen kann.</summary>
    private static Color Readable(Color text, Color background) =>
        IsReadable(text, background) && text.A >= 128 ? text
        : Contrast(Colors.White, background) >= Contrast(Colors.Black, background) ? Colors.White : Colors.Black;

    /// <summary>Kontrast von 1 (gleich) bis 21 (Schwarz auf Weiß), Formel aus den WCAG-Richtlinien.</summary>
    private static double Contrast(Color a, Color b)
    {
        var (first, second) = (Luminance(a), Luminance(b));
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Part(byte value)
        {
            var part = value / 255.0;
            return part <= 0.03928 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Part(color.R) + 0.7152 * Part(color.G) + 0.0722 * Part(color.B);
    }
}
