using System.IO;
using System.Windows;
using System.Windows.Input;

namespace Architect;

/// <summary>Ein Abzeichen, so wie es im Fenster steht.</summary>
public class BadgeRow(BadgeState state)
{
    private bool Earned => state.Earned != null;

    public string Icon => state.Badge.Icon;
    public string Title => Texts.Get(state.Badge.Key, state.Badge.Target);
    public double Opacity => Earned ? 1 : 0.55;
    public bool ShowsProgress => !Earned && state.Value != null && state.Badge.Target > 1;
    public double Progress => Math.Min(1, (double)(state.Value ?? 0) / state.Badge.Target);
    public string Detail => state switch
    {
        { Earned: not null } => Texts.Get("BadgeEarned"),
        { Value: null } => Texts.Get("BadgeUnknown"),
        { Badge.Target: 1 } => Texts.Get("BadgeOpen"),
        _ => Texts.Get("BadgeProgress", state.Value, state.Badge.Target),
    };
}

/// <summary>Zeigt Erfolge. Lädt erst beim Öffnen und gibt beim Schließen alles wieder frei.</summary>
public partial class StatsWindow : Window
{
    private readonly Func<OverlaySettings> _current; // nach dem Speichern der Einstellungen ein neues Objekt
    private readonly Achievements _achievements;
    private readonly CancellationTokenSource _closed = new();
    private List<BadgeState>? _states;
    private Message? _badgeStatus;

    private OverlaySettings Settings => _current();

    public StatsWindow(Func<OverlaySettings> settings, Achievements achievements)
    {
        InitializeComponent();
        _current = settings;
        _achievements = achievements;
        NotifyBox.IsChecked = Settings.ErfolgeMelden;
        Texts.Changed += ShowTexts;
        Loaded += async (_, _) => await LoadBadges();
        Closed += (_, _) =>
        {
            Texts.Changed -= ShowTexts;
            _closed.Cancel();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    private void ShowTexts() => ShowBadges();

    // ---------- Erfolge ----------

    private async Task LoadBadges()
    {
        if (Settings.BungieName.Length == 0)
        {
            _badgeStatus = new Message("EnterName");
            ShowBadges();
            return;
        }
        _badgeStatus = new Message("BadgeLoading");
        ShowBadges();
        try
        {
            (_states, _) = await _achievements.UpdateAsync(Settings.BungieName, _closed.Token);
            _badgeStatus = _states.Any(s => s is { Earned: null, Value: null }) ? new Message("BadgeReports") : null;
        }
        catch (Exception) when (_closed.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _badgeStatus = new Message("BadgeFailed", ex);
        }
        ShowBadges();
    }

    private void ShowBadges()
    {
        BadgeStatus.Text = _badgeStatus?.ToString() ?? "";
        BadgeCount.Text = _states == null ? "" : $"{_states.Count(s => s.Earned != null)}/{_states.Count}";
        // Erreichtes zuerst, sonst die feste Reihenfolge
        BadgeList.ItemsSource = _states?.OrderBy(s => s.Earned == null).Select(s => new BadgeRow(s)).ToList();
    }

    private void Notify_Click(object sender, RoutedEventArgs e)
    {
        var notify = NotifyBox.IsChecked == true;
        Settings.ErfolgeMelden = notify;
        Save(s => s.ErfolgeMelden = notify);
    }

    private void Save(Action<OverlaySettings> change)
    {
        try
        {
            OverlaySettings.Update(change);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            _badgeStatus = new Message("NotSaved", ex);
            BadgeStatus.Text = _badgeStatus.ToString();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
}
