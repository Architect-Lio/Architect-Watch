using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Windows.Data;
using System.Windows.Markup;

namespace Architect;

/// <summary>
/// Alle sichtbaren Texte, auf Deutsch aus Texts.de.resx und auf Englisch aus Texts.en.resx. Beide stecken in der
/// Architect.dll, damit sie bei jedem Update mitkommen. Wechselt die Sprache, ändern sich offene Fenster sofort.
/// </summary>
public class Texts : INotifyPropertyChanged
{
    // So stehen sie in settings.json
    public const string Automatic = "Automatisch", German = "Deutsch", English = "English";

    private static readonly bool GermanWindows = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
    private static readonly ResourceManager GermanTexts = new("Texts.de", typeof(Texts).Assembly);
    private static readonly ResourceManager EnglishTexts = new("Texts.en", typeof(Texts).Assembly);

    /// <summary>Ob Windows die Uhrzeit mit 24 Stunden anzeigt. Auf Deutsch ist das immer so.</summary>
    private static readonly bool Windows24Hours = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('H');

    private static bool _german = GermanWindows;

    private Texts() { }

    /// <summary>Quelle für die Bindungen in XAML.</summary>
    public static Texts Current { get; } = new();

    /// <summary>Die Sprache hat gewechselt. Gebundene Texte sind dann schon neu.</summary>
    public static event Action? Changed;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Kürzel für Anfragen bei Bungie.</summary>
    public static string Code => _german ? "de" : "en";

    public string this[string key] => Get(key);

    /// <summary>Übernimmt den Wert aus den Einstellungen. Unbekannte Werte gelten als automatisch.</summary>
    public static void Use(string setting)
    {
        var german = setting == German || setting != English && GermanWindows;
        // Für Texte, die von WPF selbst kommen, zum Beispiel "Kopieren" in Eingabefeldern
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(german ? "de" : "en");
        if (german == _german) return;
        _german = german;
        Current.PropertyChanged?.Invoke(Current, new PropertyChangedEventArgs(Binding.IndexerName));
        Changed?.Invoke();
    }

    public static string Get(string key) =>
        (_german ? GermanTexts : EnglishTexts).GetString(key, CultureInfo.InvariantCulture) ?? key;

    public static string Get(string key, params object?[] values) => string.Format(CultureInfo.InvariantCulture, Get(key), values);

    public static Binding Bind(string key) => new($"[{key}]") { Source = Current, Mode = BindingMode.OneWay };

    /// <summary>Uhrzeit ohne AM und PM, die liefert HalfOfDay.</summary>
    public static string Time(DateTime time, bool seconds) =>
        time.ToString((_german || Windows24Hours ? "HH:mm" : "h:mm") + (seconds ? ":ss" : ""), CultureInfo.InvariantCulture);

    /// <summary>" AM" oder " PM", leer bei 24 Stunden.</summary>
    public static string HalfOfDay(DateTime time) =>
        _german || Windows24Hours ? "" : time.ToString(" tt", CultureInfo.InvariantCulture);
}

/// <summary>Text in XAML: {local:Text Key}</summary>
public class TextExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) => Texts.Bind(key).ProvideValue(services);
}

/// <summary>Setzt einen gebundenen Wert in einen Text ein: {Binding Name, Converter={local:FormatText Key}}</summary>
public class FormatTextExtension(string key) : MarkupExtension, IValueConverter
{
    public override object ProvideValue(IServiceProvider services) => this;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Texts.Get(key, value);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
