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

/// <summary>Eine Zeile der Rangliste. Place ist leer, solange es keine Bestzeit gibt.</summary>
public record RankRow(string Place, RankResult Result, bool IsFriend)
{
    public string Name => Result.Player;
    public FontWeight Weight => IsFriend ? FontWeights.Normal : FontWeights.Bold; // man selbst
    public double Opacity => Result.State is RankState.Ready or RankState.Waiting ? 1 : 0.6;
    public string Best => Result.State switch
    {
        RankState.Waiting => "",
        RankState.Ready when Result.Best is { } best => $"{(int)best.TotalHours}:{best:mm\\:ss}",
        _ => "–",
    };
    public string Clears => Result.State switch { RankState.Waiting => "", RankState.Ready => $"{Result.Clears}×", _ => "–" };
    public string Note => Result switch
    {
        { State: RankState.Private } => Texts.Get("Private"),
        { State: RankState.NotFound } => Texts.Get("ErrorPlayer"),
        { State: RankState.Failed } => Texts.Get("RankFailed"),
        { SeenRuns: { } seen } => Texts.Get("RankCut", seen),
        _ => "",
    };
    public bool HasNote => Note.Length > 0;
}

/// <summary>Zeigt Erfolge und die Freunde-Rangliste. Lädt erst auf Wunsch und gibt beim Schließen alles wieder frei.</summary>
public partial class StatsWindow : Window
{
    private const int MaxFriends = 10;

    private readonly OverlaySettings _settings;
    private readonly Achievements _achievements;
    private readonly BungieTracker _tracker;
    private readonly string _apiKey;
    private readonly Leaderboard _leaderboard;
    private readonly Dictionary<string, RankResult> _results = [];
    private List<ActivityGroup>? _groups;
    private CancellationTokenSource? _comparing;
    private Message? _rankStatus;
    private bool _badgesStarted;
    private bool _groupsStarted;
    private readonly CancellationTokenSource _closed = new();
    private List<BadgeState>? _states;
    private Message? _badgeStatus;

    public StatsWindow(OverlaySettings settings, Achievements achievements, BungieTracker tracker, string apiKey)
    {
        InitializeComponent();
        _settings = settings;
        _achievements = achievements;
        _tracker = tracker;
        _apiKey = apiKey;
        _leaderboard = new Leaderboard(tracker, apiKey);
        NotifyBox.IsChecked = settings.ErfolgeMelden;
        ShowRanks();
        Loaded += (_, _) =>
        {
            Tabs.Visibility = settings is { ErfolgeAnzeigen: true, RanglisteAnzeigen: true } ? Visibility.Visible : Visibility.Collapsed;
            (settings.ErfolgeAnzeigen ? BadgeTab : RankTab).IsChecked = true;
        };
        Closed += (_, _) =>
        {
            _closed.Cancel();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    private async void Tab_Checked(object sender, RoutedEventArgs e)
    {
        var ranks = sender == RankTab;
        BadgePage.Visibility = ranks ? Visibility.Collapsed : Visibility.Visible;
        RankPage.Visibility = ranks ? Visibility.Visible : Visibility.Collapsed;
        if (ranks && !_groupsStarted)
        {
            _groupsStarted = true;
            await LoadGroups();
        }
        if (!ranks && !_badgesStarted)
        {
            _badgesStarted = true;
            await LoadBadges();
        }
    }

    // ---------- Erfolge ----------

    private async Task LoadBadges()
    {
        if (_settings.BungieName.Length == 0)
        {
            _badgeStatus = new Message("EnterName");
            ShowBadges();
            return;
        }
        _badgeStatus = new Message("BadgeLoading");
        ShowBadges();
        try
        {
            (_states, _) = await _achievements.UpdateAsync(_settings.BungieName, _closed.Token);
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
        _settings.ErfolgeMelden = notify;
        if (Save(s => s.ErfolgeMelden = notify) is not { } error) return;
        _badgeStatus = error;
        BadgeStatus.Text = error.ToString();
    }

    /// <summary>Gibt eine Meldung zurück, wenn es nicht geklappt hat.</summary>
    private static Message? Save(Action<OverlaySettings> change)
    {
        try
        {
            OverlaySettings.Update(change);
            return null;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            return new Message("NotSaved", ex);
        }
    }

    // ---------- Rangliste ----------

    private ActivityGroup? Activity => ActivityList.SelectedItem as ActivityGroup;

    private ActivityLevel? Level => Activity?.Levels.ElementAtOrDefault(
        Levels.Children.Cast<System.Windows.Controls.RadioButton>().ToList().FindIndex(l => l.IsChecked == true));

    private List<string> Players => _settings.BungieName.Length > 0 ? [_settings.BungieName, .. _settings.Freunde] : [.. _settings.Freunde];

    private async Task LoadGroups()
    {
        SetRankStatus(new Message("RankLoading"));
        try
        {
            _groups = await _tracker.GetGroupsAsync(_apiKey);
        }
        catch (Exception ex)
        {
            if (_closed.IsCancellationRequested) return;
            _groupsStarted = false; // beim nächsten Wechsel auf den Reiter neu versuchen
            SetRankStatus(new Message("StatusTracker", ex));
            return;
        }
        if (_closed.IsCancellationRequested) return;
        SetRankStatus(new Message(_settings.Freunde.Count == 0 ? "RankNoFriends" : "RankHint"));
        RaidTab.IsChecked = true;
        ShowRanks();
    }

    private void Kind_Checked(object sender, RoutedEventArgs e)
    {
        var mode = sender == RaidTab ? BungieTracker.RaidMode : BungieTracker.DungeonMode;
        ActivityList.ItemsSource = _groups?.Where(g => g.Mode == mode).ToList();
        ActivityList.SelectedIndex = 0;
    }

    private void Activity_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        Levels.Children.Clear();
        foreach (var level in Activity?.Levels ?? [])
        {
            var tab = new System.Windows.Controls.RadioButton
            {
                Style = (Style)FindResource("Tab"), GroupName = "Level", Content = level.Name.Length > 0 ? level.Name : Texts.Get("LevelUsual"),
                IsChecked = Levels.Children.Count == 0,
            };
            tab.Checked += (_, _) => Selection_Changed();
            Levels.Children.Add(tab);
        }
        Levels.Visibility = Levels.Children.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Selection_Changed();
    }

    /// <summary>Was schon geladen ist, erscheint sofort. Sonst wartet das Fenster auf den Klick.</summary>
    private void Selection_Changed()
    {
        _comparing?.Cancel();
        _results.Clear();
        ShowRanks();
        if (Activity is { } activity && Players.Count > 0 && _leaderboard.IsLoaded(Players, activity.Mode)) Compare();
    }

    private void Compare_Click(object sender, RoutedEventArgs e)
    {
        if (_comparing != null) _comparing.Cancel();
        else Compare();
    }

    private async void Compare()
    {
        if (Activity is not { } activity || Level is not { } level) return;
        var players = Players;
        if (players.Count == 0)
        {
            SetRankStatus(new Message("EnterName"));
            return;
        }
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        _comparing = cancel;
        _results.Clear();
        SetRankStatus(new Message("RankProgress", 0, players.Count));
        ShowRanks();
        try
        {
            await _leaderboard.LoadAsync(players, activity.Mode, level.Hashes, result =>
            {
                if (_comparing != cancel) return; // inzwischen ist etwas anderes ausgewählt
                _results[result.Player] = result;
                SetRankStatus(new Message("RankProgress", _results.Count, players.Count));
                ShowRanks();
            }, cancel.Token);
            if (_comparing != cancel) return;
            SetRankStatus(_results.Values.Any(r => r.ReportsMissing) ? new Message("ErrorReports") : new Message("RankRules"));
        }
        catch (OperationCanceledException)
        {
            if (_comparing == cancel && !_closed.IsCancellationRequested) SetRankStatus(new Message("RankCanceled"));
        }
        finally
        {
            if (_comparing == cancel)
            {
                _comparing = null;
                ShowRanks();
            }
        }
    }

    private void SetRankStatus(Message status)
    {
        _rankStatus = status;
        RankStatus.Text = _rankStatus.ToString();
    }

    /// <summary>Zuerst nach Bestzeit, dann nach Abschlüssen. Wer nicht abfragbar ist, steht am Ende.</summary>
    private void ShowRanks()
    {
        CompareButton.Content = Texts.Get(_comparing != null ? "Cancel" : "RankCompare");
        CompareButton.IsEnabled = Activity != null;
        var results = Players.Select(p => _results.GetValueOrDefault(p) ?? new RankResult(p, RankState.Waiting))
            .OrderBy(r => r.Best ?? TimeSpan.MaxValue).ThenBy(r => r.State is RankState.Ready or RankState.Waiting ? 0 : 1)
            .ThenByDescending(r => r.Clears).ToList();
        RankList.ItemsSource = results.Select(r => new RankRow(
            r.Best is { } best ? $"{results.Count(o => o.Best < best) + 1}" : "", r, r.Player != _settings.BungieName)).ToList();
    }

    private void Friend_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        AddFriend_Click(sender, e);
    }

    private void AddFriend_Click(object sender, RoutedEventArgs e)
    {
        var name = FriendBox.Text.Trim();
        try
        {
            BungieTracker.ParseName(name);
        }
        catch (TextException ex)
        {
            SetRankStatus(ex.Text);
            return;
        }
        if (Players.Contains(name, StringComparer.OrdinalIgnoreCase)) SetRankStatus(new Message("FriendKnown"));
        else if (_settings.Freunde.Count >= MaxFriends) SetRankStatus(new Message("FriendLimit", MaxFriends));
        else if (ChangeFriends([.. _settings.Freunde, name])) FriendBox.Text = "";
    }

    private void RemoveFriend_Click(object sender, RoutedEventArgs e)
    {
        var name = ((RankRow)((FrameworkElement)sender).DataContext).Name;
        if (ChangeFriends(_settings.Freunde.Where(f => f != name).ToList())) _results.Remove(name);
        ShowRanks();
    }

    private bool ChangeFriends(List<string> friends)
    {
        if (Save(s => s.Freunde = friends) is { } error)
        {
            SetRankStatus(error);
            return false;
        }
        _comparing?.Cancel(); // die Liste der Spieler stimmt nicht mehr
        _settings.Freunde = friends;
        SetRankStatus(new Message(friends.Count == 0 ? "RankNoFriends" : "RankHint"));
        ShowRanks();
        return true;
    }

    // ---------- Fenster ----------

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
}
