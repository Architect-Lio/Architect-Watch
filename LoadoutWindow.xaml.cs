using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Architect;

/// <summary>Eine Zeile in der Liste: ein Loadout und seine Taste.</summary>
public class LoadoutRow(DimLoadout loadout, string key) : INotifyPropertyChanged
{
    private string _key = key;
    private bool _isExpanded;
    private DimDetails? _details;

    public DimLoadout Loadout { get; } = loadout;
    public string Name => Loadout.Name;
    public string ClassName => Loadout.ClassType switch { 0 => "Titan", 1 => "Jäger", 2 => "Warlock", _ => "" };

    public string Key
    {
        get => _key;
        set
        {
            _key = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasKey)));
        }
    }

    public bool HasKey => _key.Length > 0;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            _isExpanded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
        }
    }

    /// <summary>Null, solange der Inhalt noch geladen wird.</summary>
    public DimDetails? Details
    {
        get => _details;
        set
        {
            _details = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("")); // alles neu anzeigen
        }
    }

    public string Note => _details switch
    {
        null => "Inhalt wird geladen …",
        { Missing: 1 } => "1 Gegenstand fehlt in deinem Inventar",
        { Missing: > 1 } => $"{_details.Missing} Gegenstände fehlen in deinem Inventar",
        { Items.Count: 0 } => "DIM kennt den Inhalt nicht.",
        _ => "",
    };
    public bool HasNote => Note.Length > 0;

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Weist den Loadouts aus DIM Tasten zu.</summary>
public partial class LoadoutWindow : Window
{
    private readonly DimWindow _dim;
    private readonly OverlaySettings _settings;
    private List<LoadoutRow> _rows = [];
    private int _class;

    /// <summary>Wird nach jeder Änderung mit allen vergebenen Tasten aufgerufen.</summary>
    public event Action<List<LoadoutHotkey>>? HotkeysChanged;

    private List<LoadoutHotkey> Hotkeys => _rows.Where(r => r.HasKey).Select(r => new LoadoutHotkey
    {
        Taste = r.Key, Name = r.Name, Loadout = r.Loadout.Id, Charakter = r.Loadout.Character,
    }).ToList();

    public LoadoutWindow(DimWindow dim, OverlaySettings settings)
    {
        InitializeComponent();
        _dim = dim;
        _settings = settings;
        Loaded += async (_, _) => await LoadLoadouts();
    }

    private async Task LoadLoadouts()
    {
        try
        {
            await _dim.StartHiddenAsync();
            for (var i = 0; i < 60 && !_dim.Connected && IsVisible; i++) await Task.Delay(500);
            if (!_dim.Connected)
            {
                LoadingText.Text = "DIM ist noch nicht bereit. Öffne im DIM-Menü zuerst „Inventar“ und melde dich an.";
                return;
            }

            await _dim.RefreshAsync();
            var loadouts = await _dim.GetLoadoutsAsync();
            _rows = loadouts.OrderBy(l => l.Name, LoadoutHotkey.NameOrder).Select(l => new LoadoutRow(l, _settings.LoadoutHotkeys
                .FirstOrDefault(h => h.Loadout == l.Id && h.Charakter == l.Character)?.Taste ?? "")).ToList();
            LoadoutList.ItemsSource = _rows;
            SelectCurrentClass();
            await LoadDetails();
        }
        catch (TimeoutException)
        {
            LoadingText.Text = "DIM hat die Loadouts nicht geliefert. Versuch es gleich noch einmal.";
        }
        catch (Exception ex)
        {
            LoadingText.Text = "DIM konnte nicht gestartet werden: " + ex.Message;
        }
    }

    private async Task LoadDetails()
    {
        Dictionary<string, DimDetails> details;
        try
        {
            details = await _dim.GetDetailsAsync();
        }
        catch (TimeoutException)
        {
            details = [];
        }
        foreach (var row in _rows) row.Details = details.GetValueOrDefault(row.Loadout.Id) ?? new DimDetails([], 0);
    }

    /// <summary>Wählt den Reiter der Klasse, die gerade gespielt wird, und markiert ihn mit einem Punkt.</summary>
    private void SelectCurrentClass()
    {
        ClassTabs.IsEnabled = true;
        var tabs = ClassTabs.Children.Cast<RadioButton>().ToList();
        var current = tabs.FirstOrDefault(t => (string)t.Tag == _dim.CurrentClass?.ToString());
        if (current != null)
        {
            current.Content += "  ●";
            current.ToolTip = "Spielst du gerade";
        }
        (current ?? tabs[0]).IsChecked = true;
    }

    private void Class_Checked(object sender, RoutedEventArgs e)
    {
        _class = int.Parse((string)((RadioButton)sender).Tag);
        ApplyFilter();
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        if (LoadoutList.ItemsSource == null) return;
        LoadoutList.Items.Filter = item => item is LoadoutRow row && row.Loadout.ClassType == _class &&
            row.Name.Contains(SearchBox.Text, StringComparison.CurrentCultureIgnoreCase);
        LoadingText.Text = LoadoutList.Items.Count == 0 ? "Keine Loadouts gefunden" : "";
    }

    private void Key_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if (key is Key.Tab or Key.Escape && modifiers == ModifierKeys.None) return;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin) return;

        var row = (LoadoutRow)((TextBox)sender).DataContext;
        ErrorText.Text = "";
        if (key is Key.Delete or Key.Back && modifiers == ModifierKeys.None)
        {
            SetKey(row, "");
            return;
        }
        try
        {
            SetKey(row, new KeyGestureConverter().ConvertToInvariantString(new KeyGesture(key, modifiers))!);
        }
        catch (NotSupportedException)
        {
            // Einfache Buchstaben würden sonst im Spiel und beim Schreiben fehlen.
            ErrorText.Text = "Nimm eine F-Taste, den Ziffernblock oder eine Kombination mit Strg oder Alt.";
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        SetKey((LoadoutRow)((Button)sender).DataContext, "");
    }

    private void SetKey(LoadoutRow row, string key)
    {
        if (key.Length > 0 && UsedBy(key, row) is { } other)
        {
            ErrorText.Text = $"{key} ist schon vergeben: {other}";
            return;
        }
        row.Key = key;
        HotkeysChanged?.Invoke(Hotkeys);
    }

    /// <summary>Wofür die Taste schon benutzt wird, sonst null.</summary>
    private string? UsedBy(string key, LoadoutRow except)
    {
        bool Same(string other) => string.Equals(key, other, StringComparison.OrdinalIgnoreCase);
        if (Same(_settings.TasteStartStopp)) return "Timer Start/Stopp";
        if (Same(_settings.TasteReset)) return "Timer zurücksetzen";
        if (Same(_settings.TasteKlicks)) return "Klicks durchlassen";
        if (Same(_settings.TasteLeiste)) return "Ingame-Leiste";
        var row = _rows.FirstOrDefault(r => r != except && Same(r.Key));
        return row == null ? null : $"{row.Name} ({row.ClassName})";
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
}
