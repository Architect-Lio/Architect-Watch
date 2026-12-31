using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Architect;

/// <summary>Das Menü: Bungie-Name und Schalter für alle Anzeigen.</summary>
public partial class SettingsWindow : Window
{
    /// <summary>Position der Leiste geändert, zum sofortigen Anzeigen.</summary>
    public event Action<OverlaySettings>? BarMoved;

    public SettingsWindow(OverlaySettings settings)
    {
        InitializeComponent();
        OverlayTab.IsChecked = true;
        OffsetXBox.Text = settings.LeisteVersatzX.ToString();
        OffsetYBox.Text = settings.LeisteVersatzY.ToString();
        NameBox.Text = settings.BungieName;
        ClockBox.IsChecked = settings.UhrAnzeigen;
        TimerBox.IsChecked = settings.TimerAnzeigen;
        ActivityBox.IsChecked = settings.AktivitaetAnzeigen;
        TrackerBox.IsChecked = settings.TrackerAnzeigen;
        ResetBox.IsChecked = settings.ResetAnzeigen;
        DimBox.IsChecked = settings.DimAnzeigen;
        ClicksBox.IsChecked = settings.KlicksDurchlassen;
        ClicksBox.Content = $"Klicks durchlassen (aus mit {settings.TasteKlicks})";
        UpdatesBox.IsChecked = settings.UpdatesSuchen;
        VersionText.Text = $"Installiert: Version {UpdateCheck.Current}";
        BarBox.IsChecked = settings.LeisteAnzeigen;
        BarBox.Content = $"Anzeigen (an/aus mit {settings.TasteLeiste})";
        BarGameBox.IsChecked = settings.LeisteNurImSpiel;
        (settings.LeisteUnten ? BarBottom : BarTop).IsChecked = true;
        foreach (var side in Sides) side.IsChecked = (string)side.Content == settings.LeisteSeite;
        foreach (var info in Infos)
        {
            info.IsChecked = settings.LeisteInfos.Contains((string)info.Tag);
            AddSymbols(info);
        }
        Layout.MaxHeight = SystemParameters.WorkArea.Height - 50; // auf kleinen Bildschirmen scrollen
        foreach (var position in Sides.Append(BarTop).Append(BarBottom)) position.Checked += (_, _) => PreviewBar();
        Loaded += (_, _) => Activate();
    }

    private IEnumerable<RadioButton> Sides => BarSides.Children.Cast<RadioButton>();
    private IEnumerable<ToggleButton> Infos => BarInfos.Children.Cast<ToggleButton>();

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        OverlayPage.Visibility = sender == OverlayTab ? Visibility.Visible : Visibility.Hidden;
        BarPage.Visibility = sender == BarTab ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>Zeigt vor dem Namen dieselben Symbole wie in der Leiste, damit man sie zuordnen kann.</summary>
    private void AddSymbols(ToggleButton info)
    {
        var name = (string)info.Content;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var symbol in BarSymbols.For((string)info.Tag))
            row.Children.Add(new ContentPresenter
            {
                Content = symbol, ContentTemplate = (DataTemplate)FindResource("BarSymbol"), Margin = new Thickness(0, 0, 4, 0),
                LayoutTransform = new ScaleTransform(0.85, 0.85), // sonst passt "Heute" mit zwei Symbolen nicht
            });
        row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
        info.Content = row;
        AutomationProperties.SetName(info, name);
    }

    /// <summary>Überträgt die Auswahl in die Einstellungen.</summary>
    public void ApplyTo(OverlaySettings settings)
    {
        settings.BungieName = NameBox.Text.Trim();
        settings.UhrAnzeigen = ClockBox.IsChecked == true;
        settings.TimerAnzeigen = TimerBox.IsChecked == true;
        settings.AktivitaetAnzeigen = ActivityBox.IsChecked == true;
        settings.TrackerAnzeigen = TrackerBox.IsChecked == true;
        settings.ResetAnzeigen = ResetBox.IsChecked == true;
        settings.DimAnzeigen = DimBox.IsChecked == true;
        settings.KlicksDurchlassen = ClicksBox.IsChecked == true;
        settings.UpdatesSuchen = UpdatesBox.IsChecked == true;
        settings.LeisteAnzeigen = BarBox.IsChecked == true;
        settings.LeisteNurImSpiel = BarGameBox.IsChecked == true;
        ApplyPosition(settings);
        settings.LeisteInfos = Infos.Where(i => i.IsChecked == true).Select(i => (string)i.Tag).ToList();
    }

    private void ApplyPosition(OverlaySettings settings)
    {
        settings.LeisteUnten = BarBottom.IsChecked == true;
        settings.LeisteSeite = (string?)Sides.FirstOrDefault(s => s.IsChecked == true)?.Content ?? "Mitte";
        settings.LeisteVersatzX = Offset(OffsetXBox);
        settings.LeisteVersatzY = Offset(OffsetYBox);
    }

    /// <summary>Leere oder ungültige Eingaben zählen als 0. Gespeichert werden nur leere oder gültige.</summary>
    private static int Offset(TextBox box) => int.TryParse(box.Text, out var value) ? Math.Clamp(value, -20000, 20000) : 0;

    private void PreviewBar()
    {
        var preview = new OverlaySettings();
        ApplyPosition(preview);
        BarMoved?.Invoke(preview);
    }

    private void Offset_Changed(object sender, TextChangedEventArgs e) => PreviewBar();

    private void Offset_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down)) return;
        Step((TextBox)sender, e.Key == Key.Up ? 1 : -1);
        e.Handled = true;
    }

    private void Offset_Wheel(object sender, MouseWheelEventArgs e)
    {
        Step((TextBox)sender, Math.Sign(e.Delta));
        e.Handled = true;
    }

    private static void Step(TextBox box, int direction)
    {
        var size = Keyboard.Modifiers == ModifierKeys.Shift ? 10 : 1;
        box.Text = (Offset(box) + direction * size).ToString();
        box.CaretIndex = box.Text.Length;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();

    /// <summary>Wechselt zum Reiter mit der falschen Eingabe und setzt den Cursor hinein.</summary>
    private static void ShowError(RadioButton tab, TextBox box, TextBlock errorText, string message)
    {
        tab.IsChecked = true;
        errorText.Text = message;
        box.UpdateLayout(); // erst sichtbar kann das Feld den Cursor bekommen
        box.Focus();
        box.SelectAll();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = OffsetErrorText.Text = "";
        try
        {
            var name = NameBox.Text.Trim();
            if (name.Length > 0) BungieTracker.ParseName(name); // leer ist erlaubt
        }
        catch (FormatException ex)
        {
            ShowError(OverlayTab, NameBox, ErrorText, ex.Message);
            return;
        }
        foreach (var box in new[] { OffsetXBox, OffsetYBox })
        {
            if (box.Text.Trim().Length == 0 || int.TryParse(box.Text, out _)) continue; // leer = 0
            ShowError(BarTab, box, OffsetErrorText, "Der Versatz muss eine ganze Zahl sein, zum Beispiel 20 oder -15.");
            return;
        }
        DialogResult = true;
    }
}
