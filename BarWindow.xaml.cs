using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Architect;

/// <summary>Schmale Leiste am Bildrand für das Spiel. Mausklicks gehen immer hindurch.</summary>
public partial class BarWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int WsExToolWindow = 0x80; // nicht in Alt+Tab
    private const int WsExNoActivate = 0x08000000;

    private BarTeamWindow? _team; // erst, wenn es gebraucht wird
    private bool _bottom;
    private string _side = "Mitte";
    private bool _onlyInGame;
    private int _offsetX;
    private int _offsetY;
    private double _scale = 1;
    private double _shownScale = 1;
    private IntPtr _lastForeground;
    private bool _gameInFront;
    private List<BarInfo> _infos = [];

    public BarWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => LetClicksThrough(this);
        Bar.SizeChanged += (_, _) => Fit();
        SizeChanged += (_, _) => Place();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) _team?.Hide();
        };
        Closed += (_, _) => _team?.Close();
    }

    /// <summary>Das Fenster bekommt weder Mausklicks noch den Fokus und fehlt in Alt+Tab.</summary>
    public static void LetClicksThrough(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        SetWindowLong(handle, GwlExStyle, GetWindowLong(handle, GwlExStyle) | WsExTransparent | WsExToolWindow | WsExNoActivate);
    }

    public bool AtBottom => _bottom;
    public string Side => _side;
    public double ShownScale => _shownScale;

    /// <summary>Der Bildschirm, auf dem die Leiste liegt.</summary>
    public Rect Screen => Screens.At(this, new Rect(Left, Top, ActualWidth, ActualHeight));

    /// <summary>Zeigt den Einsatztrupp an der Leiste. Ohne Zeilen verschwindet er.</summary>
    public void UpdateTeam(List<ClearRow> rows)
    {
        if (rows.Count == 0 || !IsVisible)
        {
            _team?.Hide();
            return;
        }
        if (_team == null)
        {
            _team = new BarTeamWindow(this);
            _team.CopyLook();
        }
        _team.Update(rows);
        if (_team.IsVisible) return;
        _team.Fit();
        _team.Show();
        _team.Place();
    }

    /// <summary>Nach geänderten Farben oder geänderter Schrift.</summary>
    public void LookChanged() => _team?.CopyLook();

    /// <summary>Zeigt die Leiste auch außerhalb des Spiels, solange die Einstellungen offen sind.</summary>
    public bool Previewing { get; set; }

    public void Configure(OverlaySettings settings)
    {
        _onlyInGame = settings.LeisteNurImSpiel;
        FontFamily = new FontFamily(settings.Schriftart);
        LookChanged();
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

    /// <summary>Übernimmt Bildrand, Versatz und Größe.</summary>
    public void Move(OverlaySettings settings)
    {
        _bottom = settings.LeisteUnten;
        _side = settings.LeisteSeite;
        _offsetX = settings.LeisteVersatzX;
        _offsetY = settings.LeisteVersatzY;
        _scale = settings.BarScale;
        // Am Rand nur die Ecken zur Bildschirmmitte hin abrunden, sonst alle
        var free = _offsetX != 0 || _offsetY != 0;
        Bar.CornerRadius = new CornerRadius(
            free || _bottom && _side != "Links" ? 10 : 0, free || _bottom && _side != "Rechts" ? 10 : 0,
            free || !_bottom && _side != "Rechts" ? 10 : 0, free || !_bottom && _side != "Links" ? 10 : 0);
        Fit();
        Place();
    }

    /// <summary>Vergrößert die Leiste höchstens so weit, dass sie auf den Bildschirm passt.</summary>
    public void Fit()
    {
        var screen = new Size(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        var scale = Screens.Fit(_scale, Bar.RenderSize, screen);
        BarSymbols.SetScale(scale * VisualTreeHelper.GetDpi(this).DpiScaleX);
        if (Math.Abs(scale - _shownScale) < 0.001) return;
        _shownScale = scale;
        // LayoutTransform zeichnet die Schrift in der neuen Größe, statt das fertige Bild zu strecken
        Bar.LayoutTransform = new ScaleTransform(scale, scale);
        _team?.Fit();
    }

    public void Update(string timer, Brush timerBrush, List<BarInfo> infos)
    {
        if (!infos.SequenceEqual(_infos)) InfoList.ItemsSource = _infos = infos;
        TimerText.Text = timer;
        TimerText.Foreground = TimerIcon.Foreground = timerBrush;
        Opacity = !_onlyInGame || Previewing || GameInFront() ? 1 : 0;
    }

    public void Place()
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
        left += _offsetX / dpi.DpiScaleX;
        top += _offsetY / dpi.DpiScaleY;
        // Auch bei zu großem Versatz bleibt sie ganz im Bild. Auf einen anderen Bildschirm kommt sie erst, wenn sie
        // mindestens zur Hälfte dort liegt.
        var wanted = new Rect(left, top, ActualWidth, ActualHeight);
        var screen = Screens.At(this, wanted);
        var part = Rect.Intersect(screen, wanted);
        if (part.IsEmpty || part.Width * part.Height < wanted.Width * wanted.Height / 2)
            screen = new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        Left = Screens.Inside(left, ActualWidth, screen.Left, screen.Width);
        Top = Screens.Inside(top, ActualHeight, screen.Top, screen.Height);
        _team?.Place();
    }

    /// <summary>Schaut nur nach, welches Programm im Vordergrund ist. Das Spiel selbst wird nicht berührt.</summary>
    private bool GameInFront()
    {
        var window = GetForegroundWindow();
        if (window == _lastForeground) return _gameInFront;
        _lastForeground = window;
        GetWindowThreadProcessId(window, out var id);
        return _gameInFront = GameProcess.Owns(id);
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
