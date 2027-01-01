using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Architect;

public partial class MainWindow : Window
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyToggle = 1;
    private const int HotkeyReset = 2;
    private const int HotkeyClicks = 3;
    private const int HotkeyBar = 4;
    private const int HotkeyLoadouts = 100; // 100, 101, … je Loadout
    private const uint ModNoRepeat = 0x4000;
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;

    // Nur wenn der Run gerade erst begonnen hat, kommt der Start-Sound. Beim App-Start mittendrin bleibt es still.
    private static readonly TimeSpan JustStarted = TimeSpan.FromMinutes(2);

    private readonly RunTimer _timer = new(TimeProvider.System);
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _trackerTimer = new();
    private readonly DispatcherTimer _activityTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly MediaPlayer _player = new();
    private readonly BungieTracker _tracker = new(new HttpClient(new HttpClientHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.All,
    }) { Timeout = TimeSpan.FromSeconds(20) });
    private readonly string _apiKey = ApiKey.Read();
    private OverlaySettings _settings = new();
    private readonly BarWindow _bar;
    private DimWindow? _dim;
    private DimState? _dimState; // bleibt bekannt, wenn DIM wieder beendet ist
    private DateTime _dimStateTime;
    private bool _dimBusy; // startet gerade im Hintergrund oder holt Zahlen
    private bool _editingLoadouts;
    private DateTime _lastEquip;
    private DateTime _nextDimCheck;
    private LoadoutHotkey? _waitingHotkey;
    private readonly DispatcherTimer _dimUnload = new() { Interval = TimeSpan.FromMinutes(1) };
    private DateTime _dimMenuClosed;
    private int _loadoutKeys;
    private int _class = -1;
    private PlayMode _mode = PlayMode.Orbit;
    private static readonly TimeSpan ShortTeam = TimeSpan.FromSeconds(60);
    private CurrentActivity? _teamRun;
    private DateTime? _teamSince; // seit wann die Leiste den Trupp in diesem Run zeigt
    private RunWatcher? _watcher;
    private string _watchedName = "";
    private readonly Fireteam _fireteam;
    private readonly DispatcherTimer _dimTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(6) };
    private DateTime _updateChecked;
    private readonly DispatcherTimer _gameTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool _gameSeen;
    private int _gameMissing;
    private Release? _latest;
    private CancellationTokenSource? _updateLoading;
    private Message? _updateError;
    private TrackerStats? _stats;
    private OverlaySettings? _previewing; // was die offenen Einstellungen gerade zeigen
    private Message? _status;
    private Message? _lastError;
    private Message? _notice;
    private DateTime _noticeUntil;
    private Message? _achievement;
    private DateTime _achievementUntil;
    private readonly Achievements _achievements;
    private StatsWindow? _statsWindow;
    private bool _checkingAchievements;
    private bool _refreshing;
    private bool _polling;
    private bool _clicksHotkeyWorks;
    private Point? _home; // hier soll das Overlay stehen, auch wenn es gerade ein Stück hereingerückt ist
    private double _scale = 1;
    private double _shownScale = 1;
    private SolidColorBrush _timerRunning = Brushes.White;
    private SolidColorBrush _timerPaused = Brushes.White;

    public MainWindow(bool updateFailed)
    {
        InitializeComponent();
        if (updateFailed) _lastError = _updateError = new Message("UpdateFailed");
        _bar = new BarWindow(); // erst hier, sonst gilt die Leiste als Hauptfenster
        _fireteam = new Fireteam(_tracker, _apiKey);
        _achievements = new Achievements(_tracker, _apiKey);
        _fireteam.Changed += ShowFireteam;
        _clock.Tick += (_, _) => UpdateClock();
        _trackerTimer.Tick += async (_, _) => await RefreshTracker();
        _dimTimer.Tick += async (_, _) =>
        {
            if (!NeedsDimInfos) return;
            if (_dim is { Connected: true }) await _dim.RefreshAsync();
            else if (DateTime.UtcNow >= _nextDimCheck) StartDimInBackground();
        };
        _dimUnload.Tick += (_, _) =>
        {
            _dimUnload.Stop();
            if (!NeedsDimRunning) UnloadDim();
        };
        _activityTimer.Tick += async (_, _) => await PollActivity();
        _gameTimer.Tick += (_, _) => CloseWithGame();
        _updateTimer.Tick += (_, _) => CheckForUpdate();
        _dimTimer.Tick += async (_, _) => await BarSymbols.LoadAsync(_tracker, _apiKey); // falls es beim Start nicht ging
        SourceInitialized += (_, _) =>
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!.AddHook(WndProc);
        Loaded += async (_, _) =>
        {
            LoadSettings();
            _home = new Point(_settings.PositionLinks, _settings.PositionOben);
            PlaceOverlay();
            _clock.Start();
            _dimTimer.Start();
            StartDimInBackground();
            _ = BarSymbols.LoadAsync(_tracker, _apiKey);
            CleanUpLater();
            if (StatusText.Text.Length > 0) return; // Fehlermeldung nicht überschreiben
            await RefreshAll();
        };
        Panel.SizeChanged += (_, _) => PlaceOverlay();
        StateChanged += (_, _) => PlaceOverlay();
        SystemEvents.DisplaySettingsChanged += Display_Changed;
        Texts.Changed += ShowTexts;
        Closed += (_, _) =>
        {
            _statsWindow?.Close();
            Texts.Changed -= ShowTexts;
            SystemEvents.DisplaySettingsChanged -= Display_Changed;
            UnregisterHotkeys();
        };
    }

    /// <summary>Zeigt die Zeile ganz unten an. Ohne Meldung ist sie leer.</summary>
    private void ShowStatus(Message? status)
    {
        _status = status;
        if (status?.Anonymous != null) _lastError = status;
        StatusText.Text = status?.ToString() ?? "";
    }

    private void SetStatus(string key, params object[] values) => ShowStatus(new Message(key, values));

    /// <summary>Texte, die nicht in XAML gebunden sind, in der neuen Sprache.</summary>
    private async void ShowTexts()
    {
        ShowStatus(_status);
        ShowName();
        ShowPin();
        ShowUpdate();
        ShowFireteam();
        UpdateClock();
        if (_watcher == null) return;
        try
        {
            await _watcher.LoadNameAsync();
        }
        catch (Exception)
        {
            return; // die nächste Abfrage versucht es wieder
        }
        UpdateClock();
    }

    // ---------- Einstellungen ----------

    private void LoadSettings()
    {
        ShowStatus(null);
        try
        {
            _settings = OverlaySettings.Load();
            Texts.Use(_settings.Sprache);
            if (_class < 0) _class = _settings.LetzteKlasse;
            ApplyLook(_settings);
            FontFamily = new FontFamily(_settings.Schriftart);
            if (!Autostart.Set(_settings.StartMitSpiel) && _settings.StartMitSpiel)
                SetStatus("AutostartDenied");
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or IOException)
        {
            SetStatus("SettingsError", ex is FormatException ? new TextException("ErrorColor") : ex);
        }

        ClockText.Visibility = Visible(_settings.UhrAnzeigen);
        TimerText.Visibility = Visible(_settings.TimerAnzeigen);
        TimerButtons.Visibility = Visible(_settings.TimerAnzeigen);
        ClockCard.Visibility = Visible(_settings.UhrAnzeigen || _settings.TimerAnzeigen);
        ActivityText.Visibility = Visible(_settings.AktivitaetAnzeigen);
        ShowFireteam();
        TrackerRows.Visibility = Visible(_settings.TrackerAnzeigen);
        ResetRow.Visibility = Visible(_settings.ResetAnzeigen);
        TrackerCard.Visibility = Visible(_settings.TrackerAnzeigen || _settings.ResetAnzeigen);
        DimButton.Visibility = Visible(_settings.DimAnzeigen);
        StatsButton.Visibility = Visible(_settings.ErfolgeAnzeigen || _settings.RanglisteAnzeigen);
        _statsWindow?.Close(); // zeigt sonst vielleicht Abgeschaltetes oder den alten Namen
        _scale = _settings.OverlayScale;
        PlaceOverlay();
        RaidsToday.Text = RaidsWeek.Text = DungeonsToday.Text = DungeonsWeek.Text = "–";

        _trackerTimer.Interval = TimeSpan.FromMinutes(Math.Clamp(_settings.TrackerMinuten, 2, 1440));
        _trackerTimer.IsEnabled = NeedsTracker;
        _stats = null;
        WatchActivity();
        CheckAchievements(afterRun: false);
        RegisterHotkeys();
        ApplyClickThrough();
        ApplyPin();
        UpdateClock();
        ApplyBar();
        _gameTimer.IsEnabled = _settings.SchliessenMitSpiel;
        _updateTimer.IsEnabled = _settings.UpdatesSuchen;
        ShowUpdate();
        CheckForUpdate();
    }

    /// <summary>Ein laufender Run bleibt beim Speichern der Einstellungen bekannt.</summary>
    private void WatchActivity()
    {
        if (!NeedsActivity || _settings.BungieName.Length == 0 || _apiKey.Length == 0) _watcher = null;
        else if (_watcher == null || _watchedName != _settings.BungieName)
        {
            _watchedName = _settings.BungieName;
            _watcher = new RunWatcher(_tracker, _watchedName, _apiKey);
            _watcher.Seen += Activity_Seen;
            _watcher.Finished += (activity, result) =>
            {
                if (_settings.TimerAutomatisch) _timer.Finish(activity, result);
            };
        }
        if (_watcher == null || !_settings.TimerAutomatisch) _timer.StopFollowing();
        _activityTimer.IsEnabled = _watcher != null;
    }

    private void Activity_Seen(PlayerStatus status)
    {
        if (status.Class is { } playerClass && playerClass != _class) ChangeClass(playerClass);
        if (!status.Known) return;
        _mode = status.Mode;
        if (status.Activity != _teamRun) (_teamRun, _teamSince) = (status.Activity, null);
        if (NeedsFireteam) _ = _fireteam.UpdateAsync(status.Activity, status.Party);
        if (!_settings.TimerAutomatisch) return;
        var change = _timer.Follow(status.Activity, status.Left);
        if (change == TimerChange.Started && _timer.Elapsed < JustStarted) PlaySound(_settings.SoundStart);
        if (change == TimerChange.Stopped) PlaySound(_settings.SoundStopp);
        UpdateClock();
    }

    /// <summary>Die Klasse bleibt bekannt, auch wenn Bungie gerade nicht antwortet oder Architect neu startet.</summary>
    private void ChangeClass(int playerClass)
    {
        _class = playerClass;
        if (!_settings.KlassenFarben) return;
        try
        {
            if (_previewing == null) ApplyLook(_settings);
            OverlaySettings.Update(s => s.LetzteKlasse = playerClass);
            _settings.LetzteKlasse = playerClass;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or IOException or UnauthorizedAccessException)
        {
            // Nur gemerkt für den nächsten Start. Ungültige Farben hat schon LoadSettings gemeldet.
        }
    }

    private bool NeedsFireteam => _settings.MitspielerAnzeigen || _settings is { LeisteAnzeigen: true, LeisteTrupp: true };

    private bool NeedsActivity => _settings.AktivitaetAnzeigen || NeedsFireteam || _settings.TimerAutomatisch ||
        _settings.KlassenFarben || _settings is { LeisteAnzeigen: true, LeisteProfile: true };

    private bool NeedsTracker => _settings.TrackerAnzeigen || BarWants("Heute");

    // Nur für die Warnung startet DIM nicht von selbst, wenn man es noch nie geöffnet hat.
    private bool NeedsDimInfos => _settings.DimAnzeigen && (BarWants("Post") || BarWants("Tresor") || BarWants("Power") ||
        _settings.LeisteAnzeigen && _settings.PostWarnung && DimWindow.WasUsed);

    /// <summary>Gehört die Info zu dem, was der Spieler gerade macht, oder zur Vorschau der Einstellungen?</summary>
    private bool BarShows(string info) =>
        _settings.LeisteAnzeigen && (_previewing ?? _settings).Infos(_previewing?.PreviewMode ?? _mode).Contains(info);

    private bool BarWants(string info) => _settings.LeisteAnzeigen && _settings.WantsInfo(info);

    private static Visibility Visible(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Löst eine FormatException aus, wenn eine Farbe ungültig ist.</summary>
    private void ApplyLook(OverlaySettings settings)
    {
        settings = settings.Dressed(_class);
        Look.Apply(settings, _bar);
        ClockText.Foreground = Look.Brush(settings.FarbeUhr);
        _bar.LookChanged();
        _bar.SetWarning(Look.Brush(settings.FarbeWarnung).Color, settings.PostWarnungPulsiert);
        (_timerRunning, _timerPaused) = (Look.Brush(settings.FarbeTimerAktiv), Look.Brush(settings.FarbeTimerPause));
        UpdateClock();
    }

    /// <summary>
    /// Vergrößert das Overlay und hält es auf seinem Bildschirm. Ist dort zu wenig Platz, wird es kleiner als gewünscht.
    /// </summary>
    private void PlaceOverlay()
    {
        if (_home is not { } home || WindowState != WindowState.Normal) return;
        var content = Panel.RenderSize; // Größe bei 100 %
        var screen = Screens.At(this, new Rect(home, content));
        var scale = Screens.Fit(_scale, content, screen.Size);
        if (Math.Abs(scale - _shownScale) >= 0.001)
        {
            _shownScale = scale;
            // LayoutTransform zeichnet die Schrift in der neuen Größe, statt das fertige Bild zu strecken
            Panel.LayoutTransform = new ScaleTransform(scale, scale);
        }
        Left = Screens.Inside(home.X, content.Width * scale, screen.Left, screen.Width);
        Top = Screens.Inside(home.Y, content.Height * scale, screen.Top, screen.Height);
    }

    private void Display_Changed(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        PlaceOverlay();
        _bar.Fit();
        _bar.Place();
    });

    /// <summary>Schließt das Overlay, wenn Destiny 2 lief und zweimal hintereinander nicht mehr da ist.</summary>
    private void CloseWithGame()
    {
        if (GameProcess.IsRunning())
        {
            _gameSeen = true;
            _gameMissing = 0;
        }
        else if (_gameSeen && ++_gameMissing >= 2) Close();
    }

    // ---------- Neue Version ----------

    private async void CheckForUpdate()
    {
        // Etwas Spielraum, damit der Timer nicht knapp zu früh kommt. Speichern der Einstellungen fragt nicht neu.
        if (!_settings.UpdatesSuchen || DateTime.UtcNow - _updateChecked < _updateTimer.Interval - TimeSpan.FromMinutes(1)) return;
        _updateChecked = DateTime.UtcNow;
        _latest = await UpdateCheck.GetLatestAsync() ?? _latest;
        ShowUpdate();
    }

    private async void CleanUpLater()
    {
        await Task.Delay(TimeSpan.FromMinutes(1)); // das letzte Update räumt vielleicht selbst noch auf
        if (_updateLoading == null) await Task.Run(Updater.CleanUp);
    }

    private void ShowUpdate()
    {
        if (_updateLoading != null) return; // zeigt gerade den Fortschritt
        var show = _settings.UpdatesSuchen && _latest?.Version > UpdateCheck.Current &&
            _latest.Version != UpdateCheck.Parse(_settings.UpdateAusgeblendet);
        UpdateText.Text = _updateError?.ToString() ?? Texts.Get("UpdateAvailable", _latest?.Version);
        UpdateButton.Content = Texts.Get(_updateError != null ? "UpdateInBrowser" : UpdatesByClick ? "UpdateNow" : "UpdateDownload");
        UpdateButton.ToolTip = Texts.Get(UpdatesByClick ? "UpdateNowTip" : "UpdateBrowserTip");
        UpdateButton.IsEnabled = true;
        UpdateCard.Visibility = Visible(show || _updateError != null);
    }

    private bool UpdatesByClick => _settings.UpdatePerKlick && _updateError == null && _latest != null;

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_updateLoading != null)
        {
            _updateLoading.Cancel();
            return;
        }
        if (!UpdatesByClick || !Updater.CanWrite())
        {
            OpenDownloadPage();
            return;
        }

        var version = _latest!.Version;
        using var loading = new CancellationTokenSource();
        _updateLoading = loading;
        UpdateButton.Content = Texts.Get("Cancel");
        UpdateButton.ToolTip = null;
        UpdateText.Text = Texts.Get("UpdateLoading", version);
        try
        {
            var progress = new Progress<int>(percent =>
            {
                if (_updateLoading != null && UpdateButton.IsEnabled) UpdateText.Text = Texts.Get("UpdateProgress", version, percent);
            });
            var folder = await Updater.DownloadAsync(_latest, progress, loading.Token);
            UpdateButton.IsEnabled = false;
            UpdateText.Text = Texts.Get("UpdateInstalling", version);
            await Updater.StartInstallerAsync(folder);
            ((App)Application.Current).CloseForUpdate();
            return;
        }
        catch (OperationCanceledException)
        {
            // Der Benutzer hat abgebrochen
        }
        catch (Exception ex) when (ex is UpdateException or HttpRequestException or IOException or UnauthorizedAccessException
            or InvalidDataException or Win32Exception)
        {
            _lastError = _updateError = new Message("UpdateImpossible", ex is HttpRequestException ? new TextException("UpdateOffline") : ex);
        }
        _updateLoading = null;
        ShowUpdate();
    }

    private void HideUpdate_Click(object sender, RoutedEventArgs e)
    {
        _updateLoading?.Cancel();
        _updateError = null;
        var version = _latest?.Version.ToString() ?? "";
        try
        {
            OverlaySettings.Update(s => s.UpdateAusgeblendet = version);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            SetStatus("NotSaved", ex);
        }
        _settings.UpdateAusgeblendet = version;
        ShowUpdate();
    }

    private void OpenDownloadPage()
    {
        try
        {
            Process.Start(new ProcessStartInfo(UpdateCheck.DownloadPage) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            SetStatus("BrowserFailed", ex);
        }
    }

    // ---------- Uhr und Timer ----------

    private void UpdateClock()
    {
        ClockTime.Text = Texts.Time(DateTime.Now, seconds: true);
        ClockHalf.Text = Texts.HalfOfDay(DateTime.Now);
        TimerText.Text = _timer.Elapsed.ToString(@"hh\:mm\:ss");
        TimerText.Foreground = _timer.IsRunning ? _timerRunning : _timerPaused;
        TimerButton.Content = _timer.IsRunning ? "\uE769" : "\uE768"; // Pause : Start

        ActivityText.Text = _watcher?.Text(DateTimeOffset.Now) ?? Texts.Get("NoActivity");
        if (_bar.IsVisible) UpdateBar();
        var untilReset = BungieTracker.WeekStart(DateTimeOffset.Now).AddDays(7) - DateTimeOffset.Now;
        ResetText.Text = Texts.Get("Countdown", untilReset.Days, untilReset.Hours, untilReset.Minutes);
    }

    private void ToggleTimer()
    {
        _timer.Toggle();
        PlaySound(_timer.IsRunning ? _settings.SoundStart : _settings.SoundStopp);
        UpdateClock();
    }

    private void ResetTimer()
    {
        _timer.Reset();
        UpdateClock();
    }

    private void PlaySound(string path)
    {
        if (path.Length == 0 || !_settings.SoundsAn) return;
        var fullPath = Path.GetFullPath(path, AppContext.BaseDirectory);
        if (!File.Exists(fullPath))
        {
            SetStatus("SoundMissing", path);
            return;
        }
        _player.Open(new Uri(fullPath));
        _player.Volume = Math.Clamp(_settings.Lautstaerke, 0, 100) / 100.0;
        _player.Play();
    }

    // ---------- Tracker (nur lesender Zugriff auf die offizielle Bungie-API) ----------

    private async Task RefreshAll()
    {
        if (_settings.BungieName.Length == 0)
        {
            if (_settings.TrackerAnzeigen || NeedsActivity)
                SetStatus("EnterName");
            return;
        }
        await RefreshTracker();
        await PollActivity();
    }

    private async Task PollActivity()
    {
        if (_watcher == null || _polling) return;
        _polling = true;
        var finished = false;
        try
        {
            finished = await _watcher.PollAsync(DateTimeOffset.Now);
        }
        catch (Exception ex)
        {
            SetStatus("StatusActivity", ex);
        }
        finally
        {
            _polling = false;
        }
        if (!finished) return;
        _fireteam.Forget();
        CheckAchievements(afterRun: true);
        await RefreshTracker();
    }

    // ---------- Erfolge ----------

    /// <summary>
    /// Fragt nur nach einem geschafften Run und einmal für jeden neuen Spieler. Dann ist bekannt, was schon vorher
    /// erreicht war, und später wird nur wirklich Neues gemeldet.
    /// </summary>
    private async void CheckAchievements(bool afterRun)
    {
        var name = _settings.BungieName;
        if (!_settings.ErfolgeAnzeigen || name.Length == 0 || _apiKey.Length == 0 || _checkingAchievements) return;
        if (!afterRun && Achievements.IsKnown(name)) return;
        _checkingAchievements = true;
        var beatBest = afterRun && _watcher?.BeatBest == true;
        try
        {
            await Task.Delay(AchievementDelay); // Bungie zählt einen Run nicht sofort mit
            if (!_settings.ErfolgeAnzeigen || name != _settings.BungieName) return;
            var (_, fresh) = await _achievements.UpdateAsync(name, CancellationToken.None, beatBest);
            if (!afterRun || !_settings.ErfolgeMelden || fresh.Count == 0) return;
            _achievement = fresh.Count == 1
                ? new Message("BadgeNew", new Message(fresh[0].Key, fresh[0].Target)) : new Message("BadgesNew", fresh.Count);
            _achievementUntil = DateTime.Now.AddSeconds(15);
        }
        catch (Exception)
        {
            // Nicht so wichtig, dass es eine Meldung braucht. Im Fenster steht der Grund.
        }
        finally
        {
            _checkingAchievements = false;
        }
    }

    private static readonly TimeSpan AchievementDelay = TimeSpan.FromMinutes(1);

    private void OpenStats_Click(object sender, RoutedEventArgs e)
    {
        if (_statsWindow != null)
        {
            _statsWindow.Activate();
            return;
        }
        _statsWindow = new StatsWindow(_settings, _achievements, _tracker, _apiKey);
        _statsWindow.Closed += (_, _) => _statsWindow = null;
        _statsWindow.Show();
    }

    private void ShowFireteam()
    {
        var show = _settings.MitspielerAnzeigen && _fireteam.Rows.Count > 0;
        FireteamList.ItemsSource = _fireteam.Rows.ToList(); // eine neue Liste, damit sie neu gezeichnet wird
        FireteamPanel.Visibility = Visible(show);
        FireteamTitle.Margin = new Thickness(0, _settings.AktivitaetAnzeigen ? 6 : 0, 0, 2);
        var hidden = _settings.MitspielerAnzeigen && _fireteam.Hidden;
        FireteamHidden.Visibility = Visible(hidden);
        ActivityCard.Visibility = Visible(show || hidden || _settings.AktivitaetAnzeigen);
    }

    private async Task RefreshTracker()
    {
        if (!NeedsTracker || _settings.BungieName.Length == 0 || _refreshing) return;
        if (_apiKey.Length == 0)
        {
            SetStatus("NoApiKey");
            return;
        }

        _refreshing = true;
        try
        {
            var stats = await _tracker.GetStatsAsync(_settings.BungieName, _apiKey, DateTimeOffset.Now);
            _stats = stats;
            RaidsToday.Text = stats.RaidsToday.ToString();
            RaidsWeek.Text = stats.RaidsWeek.ToString();
            DungeonsToday.Text = stats.DungeonsToday.ToString();
            DungeonsWeek.Text = stats.DungeonsWeek.ToString();
            SetStatus("Updated", DateTime.Now);
        }
        catch (Exception ex)
        {
            SetStatus("StatusTracker", ex);
        }
        finally
        {
            _refreshing = false;
        }
    }


    private async void OpenMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new SettingsWindow(_settings);
        menu.Preview += Preview;
        menu.FeedbackRequested += bug => ShowFeedback(menu, bug);
        UnregisterHotkeys(); // sonst löst das Drücken einer vergebenen Taste etwas aus
        _bar.Previewing = true;
        var save = menu.ShowDialog() == true;
        _bar.Previewing = false;
        if (!save)
        {
            EndPreview();
            return;
        }
        try
        {
            OverlaySettings.Update(menu.ApplyTo);
            _previewing = null;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            EndPreview();
            SetStatus("NotSaved", ex);
            return;
        }
        LoadSettings();
        StartDimInBackground();
        if (StatusText.Text.Length == 0) await RefreshAll(); // Fehlermeldung nicht überschreiben
    }

    /// <summary>Zeigt Sprache, Farben, Größe und Position, ohne sie zu speichern.</summary>
    private void Preview(OverlaySettings settings)
    {
        _previewing = settings == _settings ? null : settings;
        Texts.Use(settings.Sprache);
        try
        {
            ApplyLook(settings);
        }
        catch (FormatException)
        {
            // In settings.json steht eine ungültige Farbe: beim Bisherigen bleiben
        }
        _bar.Move(settings);
        _scale = settings.OverlayScale;
        PlaceOverlay();
    }

    private void EndPreview()
    {
        Preview(_settings);
        ApplyBar();
        RegisterHotkeys();
    }

    private void DimButton_Click(object sender, RoutedEventArgs e)
    {
        // Der Klick auf das Symbol hat das offene Fenster gerade erst geschlossen.
        if (DateTime.Now - _dimMenuClosed < TimeSpan.FromMilliseconds(300)) return;

        var menu = new DimMenuWindow(this, _settings.LoadoutHotkeys);
        menu.PageSelected += OpenDimPage;
        menu.EditHotkeys += EditLoadoutHotkeys;
        menu.HotkeyRemoved += hotkey =>
        {
            UnregisterHotkeys(); // vor dem Ändern der Liste
            SaveLoadoutHotkeys(_settings.LoadoutHotkeys.Where(h => h != hotkey).ToList());
            RegisterHotkeys();
            menu.ShowHotkeys(_settings.LoadoutHotkeys);
        };
        menu.Closed += (_, _) => _dimMenuClosed = DateTime.Now;
        menu.Show();
    }

    private DimWindow Dim => _dim ??= CreateDim();

    private DimWindow CreateDim()
    {
        var dim = new DimWindow { KeepInFront = _settings.Angepinnt };
        dim.Reported += state => (_dimState, _dimStateTime) = (state, DateTime.UtcNow);
        dim.IsVisibleChanged += (_, _) => UnloadDimLater();
        return dim;
    }

    /// <summary>
    /// DIM ist ein ganzer Browser und braucht mit Abstand am meisten Speicher. Dauernd läuft es nur für die Hotkeys mit,
    /// damit ein Loadout sofort wechselt. Für die Zahlen in der Leiste wird es alle paar Minuten kurz gestartet.
    /// </summary>
    private bool NeedsDimRunning => _dimBusy || _editingLoadouts || _dim is { InUse: true } || KeepsDimForHotkeys ||
        DateTime.UtcNow - _lastEquip < TimeSpan.FromSeconds(50); // erst das Loadout fertig wechseln lassen

    private bool KeepsDimForHotkeys => _settings is { DimAnzeigen: true, DimSparsam: false, LoadoutHotkeys.Count: > 0 };

    /// <summary>Beendet DIM in einer Minute, falls es dann niemand mehr braucht.</summary>
    private void UnloadDimLater()
    {
        _dimUnload.Stop();
        if (_dim != null) _dimUnload.Start();
    }

    private void UnloadDim()
    {
        _dim?.Unload();
        _dim = null;
    }

    private async void OpenDimPage(string page)
    {
        try
        {
            await Dim.OpenAsync(page);
        }
        catch (Exception ex)
        {
            SetStatus("DimOpenFailed", ex);
        }
    }

    /// <summary>
    /// Startet DIM unsichtbar, wenn Hotkeys oder Infos in der Leiste es brauchen. Nur für die Infos wird es gleich wieder
    /// beendet, sobald es die Zahlen gemeldet hat.
    /// </summary>
    private async void StartDimInBackground()
    {
        if (!_settings.DimAnzeigen)
        {
            if (!_dimBusy) UnloadDim();
            return;
        }
        if (_dimBusy) return;
        var checkInfos = NeedsDimInfos && (_dimState == null || DateTime.UtcNow >= _nextDimCheck);
        if (!KeepsDimForHotkeys && _waitingHotkey == null && !checkInfos)
        {
            UnloadDimLater();
            return;
        }

        _dimBusy = true;
        var loaded = false;
        try
        {
            await Dim.StartHiddenAsync();
            for (var i = 0; i < 120 && !Dim.Connected; i++) await Task.Delay(500);
            loaded = Dim.Connected;
            if (loaded)
            {
                // DIM meldet zuerst den Stand vom letzten Mal und gleich danach den neuen.
                await Dim.RefreshAsync();
                await Task.Delay(TimeSpan.FromSeconds(4));
            }
            if (_waitingHotkey is { } waiting && loaded) Equip(Dim, waiting);
        }
        catch (Exception ex)
        {
            SetStatus("DimStartFailed", ex);
        }
        finally
        {
            _waitingHotkey = null;
            _dimBusy = false;
            // Ohne Anmeldung bei DIM lohnt ein baldiger neuer Versuch nicht.
            _nextDimCheck = DateTime.UtcNow + (loaded ? TimeSpan.FromMinutes(9) : TimeSpan.FromMinutes(29));
        }
        if (NeedsDimRunning) UnloadDimLater();
        else UnloadDim();
    }

    private void EditLoadoutHotkeys()
    {
        UnregisterHotkeys(); // sonst löst das Drücken einer vergebenen Taste das Loadout aus
        var window = new LoadoutWindow(Dim, _settings);
        window.HotkeysChanged += SaveLoadoutHotkeys;
        _editingLoadouts = true;
        window.ShowDialog();
        _editingLoadouts = false;
        UnloadDimLater();
        RegisterHotkeys();
    }

    private void SaveLoadoutHotkeys(List<LoadoutHotkey> hotkeys)
    {
        try
        {
            OverlaySettings.Update(s => s.LoadoutHotkeys = hotkeys);
            _settings.LoadoutHotkeys = hotkeys;
            SetStatus("HotkeysSaved", hotkeys.Count);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            SetStatus("NotSaved", ex);
        }
    }

    private void EquipLoadout(LoadoutHotkey hotkey)
    {
        if (_dim is not { Connected: true } dim || _dimBusy && _settings.DimSparsam)
        {
            // Sparsam geladen wird DIM erst jetzt gestartet und rüstet das zuletzt gewählte Loadout aus, sobald es bereit ist.
            if (_settings.DimSparsam) _waitingHotkey = hotkey;
            SetStatus(_settings.DimSparsam ? "DimStartsHelp" : "DimNotReadyHelp");
            ShowNotice(new Message(_settings.DimSparsam ? "DimStarts" : "DimNotReady"));
            StartDimInBackground();
            return;
        }
        Equip(dim, hotkey);
    }

    private void Equip(DimWindow dim, LoadoutHotkey hotkey)
    {
        dim.Equip(hotkey.Loadout, hotkey.Charakter);
        _lastEquip = DateTime.UtcNow;
        UnloadDimLater();
        SetStatus("LoadoutSentAt", hotkey.Name, DateTime.Now);
        ShowNotice(new Message("LoadoutSent", hotkey.Name));
    }

    /// <summary>Zeigt für einige Sekunden eine Meldung in der Leiste.</summary>
    private void ShowNotice(Message notice)
    {
        _notice = notice;
        _noticeUntil = DateTime.Now.AddSeconds(6);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    // ---------- Tastenkürzel ----------

    private void RegisterHotkeys()
    {
        UnregisterHotkeys();
        Register(HotkeyToggle, _settings.TasteStartStopp);
        Register(HotkeyReset, _settings.TasteReset);
        _clicksHotkeyWorks = Register(HotkeyClicks, _settings.TasteKlicks);
        Register(HotkeyBar, _settings.TasteLeiste);

        if (!_settings.DimAnzeigen) return;
        _loadoutKeys = _settings.LoadoutHotkeys.Count;
        for (var i = 0; i < _loadoutKeys; i++)
            Register(HotkeyLoadouts + i, _settings.LoadoutHotkeys[i].Taste);
    }

    private bool Register(int id, string text)
    {
        if (text.Length == 0) return false;
        try
        {
            var gesture = (KeyGesture)new KeyGestureConverter().ConvertFromInvariantString(text)!;
            var key = (uint)KeyInterop.VirtualKeyFromKey(gesture.Key);
            if (RegisterHotKey(new WindowInteropHelper(this).Handle, id, (uint)gesture.Modifiers | ModNoRepeat, key)) return true;
            SetStatus("KeyTaken", text);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            SetStatus("KeyInvalid", text);
        }
        return false;
    }

    private void UnregisterHotkeys()
    {
        var handle = new WindowInteropHelper(this).Handle;
        UnregisterHotKey(handle, HotkeyToggle);
        UnregisterHotKey(handle, HotkeyReset);
        UnregisterHotKey(handle, HotkeyClicks);
        UnregisterHotKey(handle, HotkeyBar);
        for (var i = 0; i < _loadoutKeys; i++) UnregisterHotKey(handle, HotkeyLoadouts + i);
        _loadoutKeys = 0;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmHotkey) return IntPtr.Zero;
        if (wParam == HotkeyToggle) ToggleTimer();
        if (wParam == HotkeyReset) ResetTimer();
        if (wParam == HotkeyClicks) ToggleClickThrough();
        if (wParam == HotkeyBar) ToggleBar();
        var loadout = (int)wParam - HotkeyLoadouts;
        if (loadout >= 0 && loadout < _loadoutKeys) EquipLoadout(_settings.LoadoutHotkeys[loadout]);
        handled = true;
        return IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int index, int value);

    // ---------- Maus und Menü ----------

    private void ToggleClickThrough()
    {
        var enable = !_settings.KlicksDurchlassen;
        try
        {
            OverlaySettings.Update(s => s.KlicksDurchlassen = enable);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            SetStatus("NotSaved", ex);
        }
        _settings.KlicksDurchlassen = enable;
        ApplyClickThrough();
    }

    private void ApplyClickThrough()
    {
        if (_settings.KlicksDurchlassen && !_clicksHotkeyWorks) SetStatus("ClicksNeedKey");

        var handle = new WindowInteropHelper(this).Handle;
        var style = GetWindowLong(handle, GwlExStyle);
        SetWindowLong(handle, GwlExStyle, LetsClicksThrough ? style | WsExTransparent : style & ~WsExTransparent);
        ShowName();
    }

    // Ohne funktionierende Taste käme man nicht mehr an das Overlay heran.
    private bool LetsClicksThrough => _settings.KlicksDurchlassen && _clicksHotkeyWorks;

    private void ShowName() => NameText.Text = LetsClicksThrough ? Texts.Get("Locked", _settings.TasteKlicks) : "Architect";

    private void TogglePin()
    {
        var pin = !_settings.Angepinnt;
        try
        {
            OverlaySettings.Update(s => s.Angepinnt = pin);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            SetStatus("NotSaved", ex);
        }
        _settings.Angepinnt = pin;
        ApplyPin();
    }

    /// <summary>Angepinnt bleibt das Overlay vor allen Fenstern, sonst können andere Programme es überdecken.</summary>
    private void ApplyPin()
    {
        var pin = _settings.Angepinnt;
        Topmost = pin;
        if (_dim != null) _dim.KeepInFront = pin;
        ShowPin();
    }

    private void ShowPin()
    {
        var pin = _settings.Angepinnt;
        PinButton.IsChecked = pin;
        PinButton.Content = pin ? "\uE840" : "\uE718"; // gefüllte : leere Stecknadel
        PinButton.ToolTip = Texts.Get(pin ? "UnpinTip" : "PinTip");
    }

    private void ToggleBar()
    {
        var show = !_settings.LeisteAnzeigen;
        try
        {
            OverlaySettings.Update(s => s.LeisteAnzeigen = show);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            SetStatus("NotSaved", ex);
        }
        _settings.LeisteAnzeigen = show;
        ApplyBar();
    }

    private void ApplyBar()
    {
        if (!_settings.LeisteAnzeigen)
        {
            _bar.Hide();
            return;
        }
        _bar.Configure(_settings);
        UpdateBar();
        _bar.Show();
    }

    private void UpdateBar()
    {
        _bar.Update(TimerText.Text, TimerText.Foreground, BarInfos());
        _bar.UpdateTeam(BarTeam());
    }

    /// <summary>Der Trupp für die Leiste. In den offenen Einstellungen stehen Beispiele da, wenn gerade kein Run läuft.</summary>
    private List<ClearRow> BarTeam()
    {
        if (_previewing is { PreviewMode: { } mode } preview)
        {
            if (!preview.LeisteTrupp || preview.LeisteProfile && mode != PlayMode.Run) return [];
            return _fireteam.Rows.Count > 0 ? _fireteam.Rows
                : Enumerable.Range(1, 3).Select(i => new ClearRow(Texts.Get("Guardian", i), $"{i * 7}×")).ToList();
        }
        if (!_settings.LeisteTrupp || _fireteam.Rows.Count == 0) return [];
        _teamSince ??= DateTime.UtcNow;
        return _settings.LeisteTruppKurz && DateTime.UtcNow - _teamSince > ShortTeam ? [] : _fireteam.Rows;
    }

    private List<BarInfo> BarInfos()
    {
        var infos = _settings.AktivitaetAnzeigen && _watcher != null ? _watcher.BarInfos(DateTimeOffset.Now) : [];
        // Noch unbekannte Werte stehen nur in der Vorschau da, damit man sieht, was man ausgewählt hat.
        var unknown = _previewing != null ? "–" : null;
        if (BarShows("Heute") && (_stats?.RaidsToday.ToString() ?? unknown) is { } raids)
        {
            infos.Add(BarSymbols.Raid(raids));
            infos.Add(BarSymbols.Dungeon(_stats?.DungeonsToday.ToString() ?? raids));
        }
        if (_settings.DimAnzeigen)
        {
            // Alte Zahlen lösen keine Warnung aus. DIM meldet sich sonst alle fünf bis zehn Minuten.
            var full = _settings.PostWarnung && _dimState?.Postmaster >= _settings.PostWarnungAb &&
                DateTime.UtcNow - _dimStateTime < TimeSpan.FromMinutes(15);
            if ((BarShows("Post") || full) && (_dimState?.Postmaster?.ToString() ?? unknown) is { } post)
                infos.Add(new(BarSymbols.Post, $"{post}/21", Alarm: full));
            if (BarShows("Tresor") && (_dimState?.Vault?.ToString() ?? unknown) is { } vault) infos.Add(new(BarSymbols.Vault, vault));
            if (BarShows("Power") && (_dimState?.Power ?? unknown) is { } power) infos.Add(new(BarSymbols.Power, power));
        }
        if (BarShows("Reset"))
        {
            var left = BungieTracker.WeekStart(DateTimeOffset.Now).AddDays(7) - DateTimeOffset.Now;
            infos.Add(new(BarSymbols.Reset, Texts.Get("CountdownShort", left.Days, left.Hours, left.Minutes)));
        }
        if (BarShows("Uhr")) infos.Add(new(BarSymbols.Clock, Texts.Time(DateTime.Now, seconds: false) + Texts.HalfOfDay(DateTime.Now)));
        // Mit Profilen kommt die Meldung immer, sie ist die Antwort auf einen Tastendruck.
        if ((BarShows("Loadout") || _settings is { LeisteAnzeigen: true, LeisteProfile: true }) && _notice != null && DateTime.Now < _noticeUntil) infos.Add(new(BarSymbols.Notice, _notice.ToString()));
        if (_achievement != null && DateTime.Now < _achievementUntil) infos.Add(new(Achievements.Icon, _achievement.ToString()));
        return infos;
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var before = new Point(Left, Top);
        DragMove();
        if (new Point(Left, Top) == before) return; // nur geklickt
        _home = new Point(Left, Top);
        PlaceOverlay();
        _home = new Point(Left, Top);
        try
        {
            OverlaySettings.Update(s => { s.PositionLinks = Left; s.PositionOben = Top; });
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            SetStatus("PositionNotSaved", ex);
        }
    }

    private void ToggleTimer_Click(object sender, RoutedEventArgs e) => ToggleTimer();

    private void ResetTimer_Click(object sender, RoutedEventArgs e) => ResetTimer();

    private void TogglePin_Click(object sender, RoutedEventArgs e) => TogglePin();

    private void ToggleBar_Click(object sender, RoutedEventArgs e) => ToggleBar();

    private void ToggleClickThrough_Click(object sender, RoutedEventArgs e) => ToggleClickThrough();

    private async void RefreshTracker_Click(object sender, RoutedEventArgs e) => await RefreshAll();

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start("notepad.exe", $"\"{OverlaySettings.FilePath}\"");
        }
        catch (Win32Exception ex)
        {
            SetStatus("EditorFailed", ex);
        }
    }

    private async void ReloadSettings_Click(object sender, RoutedEventArgs e)
    {
        LoadSettings();
        if (StatusText.Text.Length == 0) await RefreshAll();
    }

    private void ShowFeedback(Window owner, bool bug) =>
        new FeedbackWindow(owner, bug ? Feedback.Report(_settings, this, _lastError) : null).ShowDialog();

    private void ReportBug_Click(object sender, RoutedEventArgs e) => ShowFeedback(this, bug: true);

    private void SuggestIdea_Click(object sender, RoutedEventArgs e) => ShowFeedback(this, bug: false);

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
}
