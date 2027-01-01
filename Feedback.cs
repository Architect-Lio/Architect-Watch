using System.Text;
using System.Windows;
using System.Windows.Media;

namespace Architect;

/// <summary>
/// Bereitet Fehlerberichte und Wünsche für GitHub vor. Die App schickt selbst nichts ab, sie öffnet nur das Formular.
/// In den Bericht kommen ausschließlich die Angaben aus Report, nie Namen, Konten, Pfade oder der API-Schlüssel.
/// </summary>
public static class Feedback
{
    private const string NewIssue = "https://github.com/Architect-Lio/Architect-Watch/issues/new";
    private const int MaxLength = 1500; // GitHub lehnt sehr lange Adressen ab

    /// <summary>Technische Angaben für den Fehlerbericht. Immer gleich aufgebaut, egal welche Sprache eingestellt ist.</summary>
    public static string Report(OverlaySettings settings, Visual window, Message? lastError)
    {
        var windows = Environment.OSVersion.Version;
        // Ja/Nein-Einstellungen können nichts Persönliches enthalten. Texte wie der Bungie-Name bleiben außen vor.
        var switches = typeof(OverlaySettings).GetProperties().Where(p => p.PropertyType == typeof(bool)).ToList();
        string Names(bool on) => string.Join(", ", switches.Where(p => (bool)p.GetValue(settings)! == on).Select(p => p.Name));
        return new StringBuilder()
            .Append($"Architect {UpdateCheck.Current}\n")
            .Append($"Windows {windows.Major}.{windows.Minor}.{windows.Build}, {VisualTreeHelper.GetDpi(window).DpiScaleX * 100:0} %\n")
            .Append($"Language: {Texts.Code}\n")
            .Append($"Size: {settings.OverlayGroesse} / {settings.LeisteGroesse}\n")
            .Append($"On: {Names(true)}\n")
            .Append($"Off: {Names(false)}\n")
            .Append($"Last error: {lastError?.Anonymous ?? "-"}")
            .ToString();
    }

    public static string BugPage(string report) => Page("bug.yml", ("info", report));

    public static string IdeaPage() => Page("wunsch.yml");

    /// <summary>Die Namen der Felder sind die ids in .github/ISSUE_TEMPLATE.</summary>
    private static string Page(string form, params (string Name, string Value)[] fields)
    {
        var page = new StringBuilder($"{NewIssue}?template={form}");
        foreach (var (name, value) in fields.Append(("version", UpdateCheck.Current.ToString())))
            page.Append($"&{name}={Uri.EscapeDataString(value.Length > MaxLength ? value[..MaxLength] + " …" : value)}");
        return page.ToString();
    }
}
