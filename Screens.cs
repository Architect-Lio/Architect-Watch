using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace Architect;

/// <summary>Rechnet aus, was auf einen Bildschirm passt. Alle Maße sind WPF-Einheiten, unabhängig von der Skalierung.</summary>
public static class Screens
{
    /// <summary>Der Bildschirm, auf dem der größte Teil des Bereichs liegt, sonst der nächste.</summary>
    public static Rect At(Visual visual, Rect area)
    {
        var dpi = VisualTreeHelper.GetDpi(visual);
        var pixels = new Box
        {
            Left = (int)(area.Left * dpi.DpiScaleX), Top = (int)(area.Top * dpi.DpiScaleY),
            Right = (int)(area.Right * dpi.DpiScaleX), Bottom = (int)(area.Bottom * dpi.DpiScaleY),
        };
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromRect(ref pixels, MonitorDefaultToNearest), ref info))
            return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        var screen = info.Monitor;
        return new Rect(screen.Left / dpi.DpiScaleX, screen.Top / dpi.DpiScaleY,
            (screen.Right - screen.Left) / dpi.DpiScaleX, (screen.Bottom - screen.Top) / dpi.DpiScaleY);
    }

    /// <summary>Die gewünschte Größe, oder so viel davon, wie auf den Bildschirm passt.</summary>
    public static double Fit(double scale, Size content, Size screen) => content.Width <= 0 || content.Height <= 0 ? scale
        : Math.Min(scale, Math.Min(screen.Width / content.Width, screen.Height / content.Height));

    /// <summary>Schiebt einen Bereich der angegebenen Länge zwischen start und start + room.</summary>
    public static double Inside(double value, double length, double start, double room) =>
        Math.Max(start, Math.Min(value, start + room - length));

    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Box Monitor;
        public Box Work;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref Box area, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
