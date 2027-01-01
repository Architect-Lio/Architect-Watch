using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Architect;

/// <summary>Das Menü mit allen Einstellungen, aufgeteilt auf Reiter.</summary>
public partial class SettingsWindow : Window
{
    private const int TabOverlay = 0, TabBar = 1, TabLook = 2, TabKeys = 3, TabStart = 4;

    private readonly OverlaySettings _original;
    private readonly MediaPlayer _player = new();
    private bool _loading;
    private OverlaySettings _colors; // alle Farben samt Designs der Klassen, so wie sie gerade bearbeitet sind
    private OverlaySettings _infos; // die Infos der Leiste je Profil, so wie sie gerade bearbeitet sind
    private PlayMode _profile = PlayMode.Run;
    private int _design = -1;
    private bool _designTouched;

    /// <summary>Farben, Größe oder Position der Leiste geändert, zum sofortigen Anzeigen.</summary>
    public event Action<OverlaySettings>? Preview;

    /// <summary>True für einen Fehlerbericht, false für einen Wunsch.</summary>
    public event Action<bool>? FeedbackRequested;

    public SettingsWindow(OverlaySettings settings)
    {
        InitializeComponent();
        _original = settings;
        _colors = settings.Clone();
        _infos = settings.Clone();
        NameBox.Text = settings.BungieName;
        foreach (var info in Infos) AddSymbols(info);
        for (var tab = TabOverlay; tab <= TabStart; tab++) Fill(tab, settings);
        ShowTexts();
        Texts.Changed += ShowTexts;

        Layout.MaxHeight = SystemParameters.WorkArea.Height - 50; // auf kleinen Bildschirmen scrollen
        foreach (var position in Sides.Append(BarTop).Append(BarBottom)) position.Checked += (_, _) => ShowPreview();
        foreach (var language in Languages.Children.Cast<RadioButton>()) language.Checked += (_, _) => ShowPreview();
        foreach (var color in Colors) color.Changed += () => { _designTouched = true; ShowPreview(); };
        foreach (var design in DesignTabs) design.Checked += (sender, _) => SelectDesign(int.Parse((string)((RadioButton)sender).Tag));
        foreach (var info in Infos) info.Click += (_, _) => ShowPreview();
        foreach (var profile in ProfileTabs)
            profile.Checked += (sender, _) => SelectProfile(Enum.Parse<PlayMode>((string)((RadioButton)sender).Tag));
        ProfilesBox.Click += (_, _) =>
        {
            ReadInfos();
            _infos.LeisteProfile = ProfilesBox.IsChecked == true;
            FillInfos();
            ShowPreview();
        };
        BarTeamBox.Click += (_, _) => ShowPreview();
        ClassColorsBox.Click += (_, _) =>
        {
            ShowDesigns();
            _designTouched = false; // zeigt, was nach dem Speichern gilt
            ShowPreview();
        };
        foreach (var key in HotkeyFields)
        {
            key.UsedBy = UsedBy;
            key.Message += text => ErrorText.Text = text;
        }
        SelectTab(TabOverlay);
        CheckContrast();
        Loaded += (_, _) => Activate();
        Closed += (_, _) =>
        {
            Texts.Changed -= ShowTexts;
            _player.Close();
        };
    }

    /// <summary>Texte, die nicht in XAML gebunden sind. Eine alte Fehlermeldung verschwindet beim Wechsel der Sprache.</summary>
    private void ShowTexts()
    {
        ClicksBox.Content = _original.TasteKlicks.Length > 0 ? Texts.Get("ClickThroughKey", _original.TasteKlicks) : Texts.Get("ClickThrough");
        BarBox.Content = _original.TasteLeiste.Length > 0 ? Texts.Get("ShowKey", _original.TasteLeiste) : Texts.Get("Show");
        VersionText.Text = Texts.Get("Installed", UpdateCheck.Current);
        OverlaySizeText.Text = Texts.Get("Percent", OverlaySizeSlider.Value);
        BarSizeText.Text = Texts.Get("Percent", BarSizeSlider.Value);
        OpacityText.Text = Texts.Get("Percent", OpacitySlider.Value);
        VolumeText.Text = Texts.Get("Percent", VolumeSlider.Value);
        ErrorText.Text = "";
        CheckContrast();
    }

    private IEnumerable<RadioButton> Sides => BarSides.Children.Cast<RadioButton>();
    private IEnumerable<RadioButton> ProfileTabs => Profiles.Children.Cast<RadioButton>();
    private IEnumerable<RadioButton> DesignTabs => Designs.Children.Cast<RadioButton>();
    private IEnumerable<ToggleButton> Infos => BarInfos.Children.Cast<ToggleButton>();
    private IEnumerable<HotkeyField> HotkeyFields => Keys.Children.OfType<HotkeyField>();
    private ColorField[] Colors => [BackgroundColor, FrameColor, TextColor, ClockColor, RunningColor, PausedColor, BarColor, WarnColor];

    // ---------- Reiter ----------

    private void SelectTab(int tab) => ((RadioButton)Tabs.Children[tab]).IsChecked = true;

    private int SelectedTab => Tabs.Children.Cast<RadioButton>().ToList().FindIndex(t => t.IsChecked == true);

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        for (var tab = 0; tab < Pages.Children.Count; tab++)
            Pages.Children[tab].Visibility = Tabs.Children[tab] == sender ? Visibility.Visible : Visibility.Hidden;
        ShowPreview(); // die Leiste zeigt im eigenen Reiter das gewählte Profil
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        if (SelectedTab == TabLook && _design >= 0) ResetDesign();
        else Fill(SelectedTab, new OverlaySettings());
        ShowPreview();
    }

    /// <summary>Zeigt Einstellungen in den Feldern eines Reiters an. Den Bungie-Namen lässt es in Ruhe.</summary>
    private void Fill(int tab, OverlaySettings settings)
    {
        _loading = true; // sonst zeigt jede einzelne Änderung eine Vorschau
        switch (tab)
        {
            case TabOverlay:
                var languages = Languages.Children.Cast<RadioButton>().ToList();
                (languages.Find(l => (string)l.Tag == settings.Sprache) ?? languages[0]).IsChecked = true;
                ClockBox.IsChecked = settings.UhrAnzeigen;
                TimerBox.IsChecked = settings.TimerAnzeigen;
                AutoTimerBox.IsChecked = settings.TimerAutomatisch;
                ActivityBox.IsChecked = settings.AktivitaetAnzeigen;
                FireteamBox.IsChecked = settings.MitspielerAnzeigen;
                TrackerBox.IsChecked = settings.TrackerAnzeigen;
                ResetBox.IsChecked = settings.ResetAnzeigen;
                DimBox.IsChecked = settings.DimAnzeigen;
                DimSavingBox.IsChecked = settings.DimSparsam;
                AchievementsBox.IsChecked = settings.ErfolgeAnzeigen;
                LeaderboardBox.IsChecked = settings.RanglisteAnzeigen;
                ClicksBox.IsChecked = settings.KlicksDurchlassen;

                break;
            case TabBar:
                BarBox.IsChecked = settings.LeisteAnzeigen;

                BarGameBox.IsChecked = settings.LeisteNurImSpiel;
                (settings.LeisteUnten ? BarBottom : BarTop).IsChecked = true;
                foreach (var side in Sides) side.IsChecked = (string)side.Tag == settings.LeisteSeite;
                OffsetXBox.Text = settings.LeisteVersatzX.ToString();
                OffsetYBox.Text = settings.LeisteVersatzY.ToString();
                CopyInfos(settings, _infos);
                ProfilesBox.IsChecked = settings.LeisteProfile;
                FillInfos();
                BarTeamBox.IsChecked = settings.LeisteTrupp;
                (settings.LeisteTruppKurz ? BarTeamShort : BarTeamLong).IsChecked = true;
                PostBox.IsChecked = settings.PostWarnung;
                PostLimitBox.Text = settings.PostWarnungAb.ToString();
                PulseBox.IsChecked = settings.PostWarnungPulsiert;
                break;
            case TabLook:
                OverlaySizeSlider.Value = settings.OverlayGroesse; // der Regler begrenzt selbst
                BarSizeSlider.Value = settings.LeisteGroesse;
                ClassColorsBox.IsChecked = settings.KlassenFarben;
                OpacitySlider.Value = Look.TryColor(settings.BarColor, out var bar) ? Math.Round(bar.A / 2.55) : 100;
                CopyOwnColors(settings, _colors); // die Designs der Klassen behalten ihre Farben
                FillColors();
                ShowDesigns();
                break;
            case TabKeys:
                TimerKey.Value = settings.TasteStartStopp;
                ResetKey.Value = settings.TasteReset;
                ClicksKey.Value = settings.TasteKlicks;
                BarKey.Value = settings.TasteLeiste;
                SoundsBox.IsChecked = settings.SoundsAn;
                StartSoundBox.Text = settings.SoundStart;
                StopSoundBox.Text = settings.SoundStopp;
                VolumeSlider.Value = Math.Clamp(settings.Lautstaerke, 0, 100);
                break;
            case TabStart:
                GameStartBox.IsChecked = settings.StartMitSpiel;
                GameCloseBox.IsChecked = settings.SchliessenMitSpiel;
                UpdatesBox.IsChecked = settings.UpdatesSuchen;
                ClickUpdateBox.IsChecked = settings.UpdatePerKlick;
                break;
        }
        _loading = false;
    }


    /// <summary>Überträgt die Auswahl in die Einstellungen. Ungültige Farben und Zahlen bleiben, wie sie waren.</summary>
    public void ApplyTo(OverlaySettings settings)
    {
        settings.BungieName = NameBox.Text.Trim();
        settings.Sprache = (string)Languages.Children.Cast<RadioButton>().First(l => l.IsChecked == true).Tag;
        settings.UhrAnzeigen = ClockBox.IsChecked == true;
        settings.TimerAnzeigen = TimerBox.IsChecked == true;
        settings.TimerAutomatisch = AutoTimerBox.IsChecked == true;
        settings.AktivitaetAnzeigen = ActivityBox.IsChecked == true;
        settings.MitspielerAnzeigen = FireteamBox.IsChecked == true;
        settings.TrackerAnzeigen = TrackerBox.IsChecked == true;
        settings.ResetAnzeigen = ResetBox.IsChecked == true;
        settings.DimAnzeigen = DimBox.IsChecked == true;
        settings.DimSparsam = DimSavingBox.IsChecked == true;
        settings.ErfolgeAnzeigen = AchievementsBox.IsChecked == true;
        settings.RanglisteAnzeigen = LeaderboardBox.IsChecked == true;
        settings.KlicksDurchlassen = ClicksBox.IsChecked == true;

        settings.LeisteAnzeigen = BarBox.IsChecked == true;
        settings.LeisteNurImSpiel = BarGameBox.IsChecked == true;
        settings.LeisteUnten = BarBottom.IsChecked == true;
        settings.LeisteSeite = (string?)Sides.FirstOrDefault(s => s.IsChecked == true)?.Tag ?? "Mitte";
        settings.LeisteVersatzX = Offset(OffsetXBox);
        settings.LeisteVersatzY = Offset(OffsetYBox);
        ReadInfos();
        CopyInfos(_infos, settings);

        settings.LeisteTrupp = BarTeamBox.IsChecked == true;
        settings.LeisteTruppKurz = BarTeamShort.IsChecked == true;
        settings.PostWarnung = PostBox.IsChecked == true;
        if (int.TryParse(PostLimitBox.Text, out var limit)) settings.PostWarnungAb = Math.Clamp(limit, 1, 21);
        settings.PostWarnungPulsiert = PulseBox.IsChecked == true;

        settings.OverlayGroesse = (int)Math.Round(OverlaySizeSlider.Value);
        settings.LeisteGroesse = (int)Math.Round(BarSizeSlider.Value);

        ReadColors();
        CopyOwnColors(_colors, settings);
        settings.KlassenFarben = ClassColorsBox.IsChecked == true;
        settings.DesignTitan = _colors.DesignTitan.Clone();
        settings.DesignJaeger = _colors.DesignJaeger.Clone();
        settings.DesignWarlock = _colors.DesignWarlock.Clone();

        settings.TasteStartStopp = TimerKey.Value;
        settings.TasteReset = ResetKey.Value;
        settings.TasteKlicks = ClicksKey.Value;
        settings.TasteLeiste = BarKey.Value;
        settings.SoundsAn = SoundsBox.IsChecked == true;
        settings.SoundStart = StartSoundBox.Text.Trim();
        settings.SoundStopp = StopSoundBox.Text.Trim();
        settings.Lautstaerke = (int)VolumeSlider.Value;

        settings.StartMitSpiel = GameStartBox.IsChecked == true;
        settings.SchliessenMitSpiel = GameCloseBox.IsChecked == true;
        settings.UpdatesSuchen = UpdatesBox.IsChecked == true;
        settings.UpdatePerKlick = ClickUpdateBox.IsChecked == true;
    }

    private void ShowPreview()
    {
        if (_loading || !IsLoaded) return;
        CheckContrast();
        var preview = _original.Clone();
        ApplyTo(preview);
        if (_designTouched) preview.PreviewDesign = _design;
        if (SelectedTab == TabBar) preview.PreviewMode = _profile; // sonst zeigt die Leiste, was gerade gilt
        Preview?.Invoke(preview);
    }

    // ---------- Ingame-Leiste ----------

    /// <summary>Zeigt vor dem Namen dieselben Symbole wie in der Leiste, damit man sie zuordnen kann.</summary>
    private void AddSymbols(ToggleButton info)
    {
        var name = BindingOperations.GetBinding(info, ContentProperty);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var symbol in BarSymbols.For((string)info.Tag))
            row.Children.Add(new ContentPresenter
            {
                Content = symbol, ContentTemplate = (DataTemplate)FindResource("BarSymbol"), Margin = new Thickness(0, 0, 4, 0),
                LayoutTransform = new ScaleTransform(0.85, 0.85), // sonst passt "Heute" mit zwei Symbolen nicht
            });
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        label.SetBinding(TextBlock.TextProperty, name);
        row.Children.Add(label);
        info.Content = row;
        info.SetBinding(AutomationProperties.NameProperty, name);
    }

    /// <summary>Die Auswahl der Profile erscheint nur, wenn sie an sind. Sonst gilt eine Auswahl für alles.</summary>
    private void FillInfos()
    {
        Profiles.Visibility = _infos.LeisteProfile ? Visibility.Visible : Visibility.Hidden;
        foreach (var profile in ProfileTabs) profile.IsChecked = (string)profile.Tag == _profile.ToString();
        foreach (var info in Infos)
        {
            var always = _infos.LeisteProfile && (string)info.Tag == "Loadout"; // kommt mit Profilen immer
            info.IsChecked = always || _infos.Infos(_profile).Contains((string)info.Tag);
            info.IsEnabled = !always;
        }
    }

    private void SelectProfile(PlayMode profile)
    {
        if (profile == _profile) return;
        ReadInfos();
        _profile = profile;
        FillInfos();
        ShowPreview();
    }

    private void ReadInfos()
    {
        var chosen = Infos.Where(i => i.IsChecked == true && i.IsEnabled).Select(i => (string)i.Tag).ToList();
        if (!_infos.LeisteProfile) _infos.LeisteInfos = chosen;
        else if (_profile == PlayMode.Run) _infos.LeisteInfosRaid = chosen;
        else if (_profile == PlayMode.Orbit) _infos.LeisteInfosOrbit = chosen;
        else _infos.LeisteInfosSonst = chosen;
    }

    private static void CopyInfos(OverlaySettings from, OverlaySettings to)
    {
        to.LeisteProfile = from.LeisteProfile;
        to.LeisteInfos = [.. from.LeisteInfos];
        to.LeisteInfosRaid = [.. from.LeisteInfosRaid];
        to.LeisteInfosOrbit = [.. from.LeisteInfosOrbit];
        to.LeisteInfosSonst = [.. from.LeisteInfosSonst];
    }

    /// <summary>Leere oder ungültige Eingaben zählen als 0. Gespeichert werden nur leere oder gültige.</summary>
    private static int Offset(TextBox box) => int.TryParse(box.Text, out var value) ? Math.Clamp(value, -20000, 20000) : 0;

    private void Offset_Changed(object sender, TextChangedEventArgs e) => ShowPreview();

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

    // ---------- Aussehen ----------

    /// <summary>Die Auswahl der Klassen erscheint nur, wenn ihre Designs an sind.</summary>
    private void ShowDesigns()
    {
        var show = ClassColorsBox.IsChecked == true;
        Designs.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        if (!show || _design < 0) DesignTabs.First().IsChecked = true;
    }

    /// <summary>Wechselt, welche Farben die Felder zeigen. Die bisherigen bleiben gemerkt.</summary>
    private void SelectDesign(int design)
    {
        if (design == _design) return;
        ReadColors();
        _design = design;
        _loading = true;
        FillColors();
        _loading = false;
        _designTouched = true;
        ShowPreview();
    }

    private void ResetDesign()
    {
        var defaults = new OverlaySettings().Design(_design);
        if (_design == 0) _colors.DesignTitan = defaults;
        else if (_design == 1) _colors.DesignJaeger = defaults;
        else _colors.DesignWarlock = defaults;
        _loading = true;
        FillColors();
        _loading = false;
        _designTouched = true;
    }

    private void FillColors()
    {
        var own = _design < 0;
        var design = own ? null : _colors.Design(_design);
        BackgroundColor.Value = WithoutAlpha(design?.FarbeHintergrund ?? _colors.FarbeHintergrund);
        FrameColor.Value = Short(design?.FarbeRahmen ?? _colors.FarbeRahmen);
        TextColor.Value = Short(design?.FarbeText ?? _colors.FarbeText);
        ClockColor.Value = Short(design?.FarbeUhr ?? _colors.FarbeUhr);
        BarColor.Value = WithoutAlpha(design?.FarbeLeiste ?? _colors.BarColor);
        RunningColor.Value = Short(_colors.FarbeTimerAktiv);
        PausedColor.Value = Short(_colors.FarbeTimerPause);
        WarnColor.Value = Short(_colors.FarbeWarnung);
        // Diese Farben gelten für alle Klassen
        foreach (var shared in new[] { RunningColor, PausedColor, WarnColor })
        {
            shared.IsEnabled = own;
            shared.Opacity = own ? 1 : 0.4;
        }
    }

    /// <summary>Merkt sich die Felder. Ungültige Farben bleiben, wie sie waren.</summary>
    private void ReadColors()
    {
        static string Valid(ColorField field, string before) => field.IsValid ? field.Value : before;
        var ownBar = _design < 0 ? Valid(BarColor, _colors.BarColor) : _colors.BarColor;
        if (Look.TryColor(ownBar, out var bar))
        {
            bar.A = (byte)Math.Round(OpacitySlider.Value * 2.55); // gilt für alle Designs
            _colors.FarbeLeiste = bar.ToString();
        }
        if (_design >= 0)
        {
            var design = _colors.Design(_design);
            design.FarbeHintergrund = Valid(BackgroundColor, design.FarbeHintergrund);
            design.FarbeLeiste = Valid(BarColor, design.FarbeLeiste);
            design.FarbeRahmen = Valid(FrameColor, design.FarbeRahmen);
            design.FarbeText = Valid(TextColor, design.FarbeText);
            design.FarbeUhr = Valid(ClockColor, design.FarbeUhr);
            return;
        }
        _colors.FarbeHintergrund = Valid(BackgroundColor, _colors.FarbeHintergrund);
        _colors.FarbeRahmen = Valid(FrameColor, _colors.FarbeRahmen);
        _colors.FarbeText = Valid(TextColor, _colors.FarbeText);
        _colors.FarbeUhr = Valid(ClockColor, _colors.FarbeUhr);
        _colors.FarbeTimerAktiv = Valid(RunningColor, _colors.FarbeTimerAktiv);
        _colors.FarbeTimerPause = Valid(PausedColor, _colors.FarbeTimerPause);
        _colors.FarbeWarnung = Valid(WarnColor, _colors.FarbeWarnung);
    }

    private static void CopyOwnColors(OverlaySettings from, OverlaySettings to)
    {
        to.FarbeHintergrund = from.FarbeHintergrund;
        to.FarbeLeiste = from.FarbeLeiste;
        to.FarbeRahmen = from.FarbeRahmen;
        to.FarbeText = from.FarbeText;
        to.FarbeUhr = from.FarbeUhr;
        to.FarbeTimerAktiv = from.FarbeTimerAktiv;
        to.FarbeTimerPause = from.FarbeTimerPause;
        to.FarbeWarnung = from.FarbeWarnung;
    }

    /// <summary>#CC12141C wird zu #12141C. Wie durchsichtig die Leiste ist, steht im Regler.</summary>
    private static string WithoutAlpha(string text) =>
        Look.TryColor(text, out var color) ? $"#{color.R:X2}{color.G:X2}{color.B:X2}" : text;

    /// <summary>Lässt die Deckkraft weg, wenn die Farbe ganz deckend ist.</summary>
    private static string Short(string text) => Look.TryColor(text, out var color) && color.A < 255 ? text : WithoutAlpha(text);

    private void Size_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        (sender == OverlaySizeSlider ? OverlaySizeText : BarSizeText).Text = Texts.Get("Percent", e.NewValue);
        ShowPreview();
    }

    private void Opacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        OpacityText.Text = Texts.Get("Percent", e.NewValue);
        ShowPreview();
    }

    private void CheckContrast()
    {
        var hard = Look.TryColor(TextColor.Value, out var text) &&
            new[] { BackgroundColor, BarColor }.Any(c => Look.TryColor(c.Value, out var back) && !Look.IsReadable(text, back));
        ContrastText.Text = hard ? Texts.Get("LowContrast") : "";
    }

    // ---------- Tasten und Sounds ----------

    private string? UsedBy(HotkeyField field, string key)
    {
        bool Same(string other) => string.Equals(key, other, StringComparison.OrdinalIgnoreCase);
        return HotkeyFields.FirstOrDefault(f => f != field && Same(f.Value))?.Label
            ?? _original.LoadoutHotkeys.FirstOrDefault(h => Same(h.Taste))?.Name;
    }

    private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => VolumeText.Text = Texts.Get("Percent", e.NewValue);

    private void ChooseSound_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = Texts.Get("ChooseSound"), Filter = Texts.Get("Sounds") + " (*.mp3;*.wav)|*.mp3;*.wav" };
        if (dialog.ShowDialog(this) == true) ((TextBox)((Button)sender).Tag).Text = dialog.FileName;
    }

    private void PlaySound_Click(object sender, RoutedEventArgs e)
    {
        var box = (TextBox)((Button)sender).Tag;
        if (box.Text.Trim().Length == 0) return;
        if (!SoundExists(box))
        {
            ErrorText.Text = Texts.Get("SoundMissing", box.Text);
            return;
        }
        ErrorText.Text = "";
        _player.Open(new Uri(SoundPath(box)));
        _player.Volume = VolumeSlider.Value / 100;
        _player.Play();
    }

    private static string SoundPath(TextBox box) => Path.GetFullPath(box.Text.Trim(), AppContext.BaseDirectory);

    private static bool SoundExists(TextBox box)
    {
        try
        {
            return File.Exists(SoundPath(box));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    // ---------- Speichern ----------

    private void Bug_Click(object sender, RoutedEventArgs e) => FeedbackRequested?.Invoke(true);

    private void Idea_Click(object sender, RoutedEventArgs e) => FeedbackRequested?.Invoke(false);

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();

    /// <summary>Wechselt zum Reiter mit der falschen Eingabe und setzt den Cursor hinein.</summary>
    private void ShowError(int tab, TextBox box, string message)
    {
        SelectTab(tab);
        ErrorText.Text = message;
        box.UpdateLayout(); // erst sichtbar kann das Feld den Cursor bekommen
        box.Focus();
        box.SelectAll();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        try
        {
            var name = NameBox.Text.Trim();
            if (name.Length > 0) BungieTracker.ParseName(name); // leer ist erlaubt
        }
        catch (TextException ex)
        {
            ShowError(TabOverlay, NameBox, ex.Text.ToString());
            return;
        }
        foreach (var box in new[] { OffsetXBox, OffsetYBox })
        {
            if (box.Text.Trim().Length == 0 || int.TryParse(box.Text, out _)) continue; // leer = 0
            ShowError(TabBar, box, Texts.Get("InvalidOffset"));
            return;
        }
        if (!int.TryParse(PostLimitBox.Text, out var limit) || limit is < 1 or > 21)
        {
            ShowError(TabBar, PostLimitBox, Texts.Get("InvalidPostLimit"));
            return;
        }
        if (Colors.FirstOrDefault(c => !c.IsValid) is { } color)
        {
            ShowError(TabLook, color.Box, Texts.Get("InvalidColor", color.Label));
            return;
        }
        foreach (var field in HotkeyFields)
        {
            if (field.Value.Length == 0 || UsedBy(field, field.Value) is not { } other) continue;
            ShowError(TabKeys, field.Box, Texts.Get("KeyTwice", field.Value, field.Label, other));
            return;
        }
        foreach (var box in new[] { StartSoundBox, StopSoundBox })
        {
            if (box.Text.Trim().Length == 0 || SoundExists(box)) continue;
            ShowError(TabKeys, box, Texts.Get("SoundMissing", box.Text));
            return;
        }
        DialogResult = true;
    }
}
