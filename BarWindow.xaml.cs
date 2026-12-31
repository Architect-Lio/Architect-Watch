using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Architect;

/// <summary>Schmale Leiste am Bildrand für das Spiel. Mausklicks gehen immer hindurch.</summary>
public partial class BarWindow : Window
{
    private const string GameProcess = "destiny2";
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int WsExToolWindow = 0x80; // nicht in Alt+Tab
    private const int WsExNoActivate = 0x08000000;

    private bool _bottom;
    private string _side = "Mitte";
    private bool _onlyInGame;
    private int _offsetX;
    private int _offsetY;
    private IntPtr _lastForeground;
    private bool _gameInFront;
    private List<BarInfo> _infos = [];

    public BarWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, GwlExStyle,
                GetWindowLong(handle, GwlExStyle) | WsExTransparent | WsExToolWindow | WsExNoActivate);
        };
        SizeChanged += (_, _) => Place();
    }

    public void Configure(OverlaySettings settings)
    {
        _onlyInGame = settings.LeisteNurImSpiel;
        FontFamily = new FontFamily(settings.Schriftart);
        Move(settings);
    }

    /// <summary>
    /// Legt die Warnfarbe fest. Pulsiert die Farbe selbst, stört es nicht, dass die Leiste ihre Infos ständig neu aufbaut.
    /// </summary>
    public void SetWarning(Color color, bool pulse)
    {
        var brush = new SolidColorBrush(color);
        if (pulse)
        {
            var animation = new DoubleAnimation(1, 0.4, TimeSpan.FromSeconds(0.9))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Timeline.SetDesiredFrameRate(animation, 15); // schont die Leistung im Spiel
            brush.BeginAnimation(Brush.OpacityProperty, animation);
        }
        Resources["WarnBrush"] = brush;
    }

    /// <summary>Übernimmt Bildrand und Versatz.</summary>
    public void Move(OverlaySettings settings)
    {
        _bottom = settings.LeisteUnten;
        _side = settings.LeisteSeite;
        _offsetX = settings.LeisteVersatzX;
        _offsetY = settings.LeisteVersatzY;
        // Am Rand nur die Ecken zur Bildschirmmitte hin abrunden, sonst alle
        var free = _offsetX != 0 || _offsetY != 0;
        Bar.CornerRadius = new CornerRadius(
            free || _bottom && _side != "Links" ? 10 : 0, free || _bottom && _side != "Rechts" ? 10 : 0,
            free || !_bottom && _side != "Rechts" ? 10 : 0, free || !_bottom && _side != "Links" ? 10 : 0);
        Place();
    }

    public void Update(string timer, Brush timerBrush, List<BarInfo> infos)
    {
        if (!infos.SequenceEqual(_infos)) InfoList.ItemsSource = _infos = infos;
        TimerText.Text = timer;
        TimerText.Foreground = TimerIcon.Foreground = timerBrush;
        Opacity = !_onlyInGame || GameInFront() ? 1 : 0;
    }

    private void Place()
    {
        var left = _side switch
        {
            "Links" => 0,
            "Rechts" => SystemParameters.PrimaryScreenWidth - ActualWidth,
            _ => (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2,
        };
        var top = _bottom ? SystemParameters.PrimaryScreenHeight - ActualHeight : 0;

        // WPF rechnet unabhängig von der Skalierung, der Versatz ist in echten Pixeln.
        var dpi = VisualTreeHelper.GetDpi(this);
        Left = Inside(left + _offsetX / dpi.DpiScaleX,
            SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenWidth - ActualWidth);
        Top = Inside(top + _offsetY / dpi.DpiScaleY,
            SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenHeight - ActualHeight);
    }

    /// <summary>Hält die Leiste auf den Bildschirmen, auch bei zu großem Versatz.</summary>
    private static double Inside(double value, double start, double room) =>
        Math.Max(start, Math.Min(value, start + room));

    /// <summary>Schaut nur nach, welches Programm im Vordergrund ist. Das Spiel selbst wird nicht berührt.</summary>
    private bool GameInFront()
    {
        var window = GetForegroundWindow();
        if (window == _lastForeground) return _gameInFront;
        _lastForeground = window;
        GetWindowThreadProcessId(window, out var id);
        try
        {
            using var process = Process.GetProcessById((int)id);
            _gameInFront = process.ProcessName.Equals(GameProcess, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            _gameInFront = false; // Programm wurde gerade beendet
        }
        return _gameInFront;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int index, int value);
}
