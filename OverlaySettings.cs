using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Architect;

/// <summary>Eine Taste, die ein DIM-Loadout ausrüstet.</summary>
public class LoadoutHotkey
{
    public string Taste { get; set; } = "";
    public string Name { get; set; } = "";
    public string Loadout { get; set; } = "";
    public string Charakter { get; set; } = "";

    /// <summary>Sortiert Loadout-Namen: Zahlen nach ihrem Wert (2 vor 10), danach alphabetisch.</summary>
    public static readonly StringComparer NameOrder =
        StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);
}

/// <summary>Die Farben für eine Klasse. Die Deckkraft der Leiste gilt für alle gemeinsam.</summary>
public class ClassDesign
{
    public string FarbeHintergrund { get; set; } = "";
    public string FarbeLeiste { get; set; } = "";
    public string FarbeRahmen { get; set; } = "";
    public string FarbeText { get; set; } = "";
    public string FarbeUhr { get; set; } = "";

    public ClassDesign Clone() => (ClassDesign)MemberwiseClone();
}

/// <summary>Alles, was sich ohne Neubauen ändern lässt. Liegt als settings.json neben der EXE.</summary>
public class OverlaySettings
{
    public string Sprache { get; set; } = Texts.Automatic; // Automatisch, Deutsch oder English

    public bool UhrAnzeigen { get; set; } = true;
    public bool TimerAnzeigen { get; set; } = true;
    public bool TimerAutomatisch { get; set; } = true; // startet und stoppt mit Raid oder Dungeon
    public bool TrackerAnzeigen { get; set; } = true;
    public bool AktivitaetAnzeigen { get; set; } = true;
    public bool MitspielerAnzeigen { get; set; } = true; // Abschlüsse des Einsatztrupps im laufenden Raid oder Dungeon
    public bool ResetAnzeigen { get; set; } = true;
    public bool DimAnzeigen { get; set; } = true;
    public bool DimSparsam { get; set; } = false; // DIM auch dann beenden, wenn Loadout-Hotkeys vergeben sind

    public bool ErfolgeAnzeigen { get; set; } = true;
    public bool ErfolgeMelden { get; set; } = true; // neue Erfolge kurz in der Leiste zeigen

    // Freunde-Rangliste: Bungie-Namen wie Name#1234. Sie stehen nur hier und werden nur bei Bungie nachgeschlagen
    public bool RanglisteAnzeigen { get; set; } = true;
    public List<string> Freunde { get; set; } = [];

    // Schmale Leiste für das Spiel. LeisteSeite: Links, Mitte oder Rechts
    public bool LeisteAnzeigen { get; set; } = true;
    public bool LeisteNurImSpiel { get; set; } = false;
    public bool LeisteUnten { get; set; } = false;
    public string LeisteSeite { get; set; } = "Mitte";

    // Verschiebung in Pixeln: X nach rechts, Y nach unten, negativ in die Gegenrichtung
    public int LeisteVersatzX { get; set; } = 0;
    public int LeisteVersatzY { get; set; } = 0;

    // Zusätzliche Infos: Uhr, Heute, Reset, Post, Tresor, Power, Loadout
    public List<string> LeisteInfos { get; set; } = ["Uhr", "Heute", "Loadout"];

    // true = je nach Aktivität andere Infos statt LeisteInfos
    public bool LeisteProfile { get; set; } = false;
    public List<string> LeisteInfosRaid { get; set; } = ["Uhr"]; // Raid und Dungeon
    public List<string> LeisteInfosOrbit { get; set; } = ["Uhr", "Heute", "Reset", "Post", "Tresor"]; // auch soziale Bereiche
    public List<string> LeisteInfosSonst { get; set; } = ["Uhr", "Heute"];

    // Einsatztrupp mit Abschlüssen an der Leiste, nur im Raid oder Dungeon
    public bool LeisteTrupp { get; set; } = true;
    public bool LeisteTruppKurz { get; set; } = false; // true = nur die ersten 60 Sekunden

    // Größe in Prozent, 75 bis 200
    public int OverlayGroesse { get; set; } = 100;
    public int LeisteGroesse { get; set; } = 100;

    // true = das Overlay bleibt vor allen anderen Fenstern (Stecknadel)
    public bool Angepinnt { get; set; } = false;

    // Warnung in der Leiste, wenn so viele der 21 Plätze in der Poststelle belegt sind
    public bool PostWarnung { get; set; } = true;
    public int PostWarnungAb { get; set; } = 18;
    public bool PostWarnungPulsiert { get; set; } = true;
    public string FarbeWarnung { get; set; } = "#FF7A4D";

    // true = Mausklicks gehen durch das Overlay hindurch ins Spiel
    public bool KlicksDurchlassen { get; set; } = false;

    // Farben: #RRGGBB oder #AARRGGBB (AA = Deckkraft, wirkt nur bei der Leiste)
    public string FarbeHintergrund { get; set; } = "#CC12141C";
    public string FarbeLeiste { get; set; } = ""; // leer = wie der Hintergrund
    public string FarbeRahmen { get; set; } = "#FF3A4060";
    public string FarbeUhr { get; set; } = "#FFFFFF";
    public string FarbeText { get; set; } = "#D5DAE8";
    public string FarbeTimerAktiv { get; set; } = "#5FE3A1";
    public string FarbeTimerPause { get; set; } = "#8C93A8";
    public string Schriftart { get; set; } = "Segoe UI";

    // true = Hintergrund, Leiste, Rahmen, Schrift und Uhr richten sich nach der gespielten Klasse
    public bool KlassenFarben { get; set; } = false;
    public ClassDesign DesignTitan { get; set; } = new()
    {
        FarbeHintergrund = "#1B1210", FarbeLeiste = "#1B1210", FarbeRahmen = "#B5482F", FarbeText = "#F0DCD4", FarbeUhr = "#FF9A7A",
    };
    public ClassDesign DesignJaeger { get; set; } = new()
    {
        FarbeHintergrund = "#0E1720", FarbeLeiste = "#0E1720", FarbeRahmen = "#2F7FB5", FarbeText = "#D6E6F2", FarbeUhr = "#7CC7FF",
    };
    public ClassDesign DesignWarlock { get; set; } = new()
    {
        FarbeHintergrund = "#1A160A", FarbeLeiste = "#1A160A", FarbeRahmen = "#C79A2B", FarbeText = "#F3E8CC", FarbeUhr = "#FFD56B",
    };
    public int LetzteKlasse { get; set; } = -1; // 0 Titan, 1 Jäger, 2 Warlock, damit das Design gleich beim Start stimmt

    public string TasteStartStopp { get; set; } = "Ctrl+Alt+S";
    public string TasteReset { get; set; } = "Ctrl+Alt+R";
    public string TasteKlicks { get; set; } = "Ctrl+Alt+K";
    public string TasteLeiste { get; set; } = "Ctrl+Alt+B";

    // Wird im DIM-Menü unter "Loadout-Hotkeys" eingestellt
    public List<LoadoutHotkey> LoadoutHotkeys { get; set; } = [];

    // MP3 oder WAV, leer = kein Sound
    public bool SoundsAn { get; set; } = true;
    public string SoundStart { get; set; } = "";
    public string SoundStopp { get; set; } = "";
    public int Lautstaerke { get; set; } = 30;

    public string BungieName { get; set; } = "";
    public int TrackerMinuten { get; set; } = 5;

    // Startet Architect zusammen mit Destiny 2 und schließt es auf Wunsch auch wieder
    public bool StartMitSpiel { get; set; } = false;
    public bool SchliessenMitSpiel { get; set; } = false;

    // Fragt auf GitHub nach einer neuen Version. UpdateAusgeblendet = Version, die nicht mehr gemeldet wird
    public bool UpdatesSuchen { get; set; } = true;
    public bool UpdatePerKlick { get; set; } = true; // false = Download im Browser
    public string UpdateAusgeblendet { get; set; } = "";

    public double PositionLinks { get; set; } = 40;
    public double PositionOben { get; set; } = 40;

    [JsonIgnore]
    public string BarColor => FarbeLeiste.Length > 0 ? FarbeLeiste : FarbeHintergrund;

    /// <summary>Nur für die Vorschau: die Infos für diese Aktivität zeigen. Null = wie im Betrieb.</summary>
    [JsonIgnore]
    public PlayMode? PreviewMode { get; set; }

    /// <summary>Die Infos der Leiste für das, was der Spieler gerade macht.</summary>
    public List<string> Infos(PlayMode mode) => !LeisteProfile ? LeisteInfos
        : mode switch { PlayMode.Run => LeisteInfosRaid, PlayMode.Orbit => LeisteInfosOrbit, _ => LeisteInfosSonst };

    /// <summary>True, wenn die Info irgendwann gezeigt wird.</summary>
    public bool WantsInfo(string info) => !LeisteProfile ? LeisteInfos.Contains(info)
        : LeisteInfosRaid.Contains(info) || LeisteInfosOrbit.Contains(info) || LeisteInfosSonst.Contains(info);

    /// <summary>Nur für die Vorschau: dieses Design zeigen, -1 = eigene Farben. Null = wie im Betrieb.</summary>
    [JsonIgnore]
    public int? PreviewDesign { get; set; }

    public ClassDesign Design(int playerClass) => playerClass switch { 0 => DesignTitan, 1 => DesignJaeger, _ => DesignWarlock };

    /// <summary>Die Einstellungen mit den Farben, die gerade gelten sollen. Gespeichert wird davon nichts.</summary>
    public OverlaySettings Dressed(int playerClass)
    {
        var shown = PreviewDesign ?? (KlassenFarben ? playerClass : -1);
        if (shown is < 0 or > 2) return this;
        var design = Design(shown);
        var dressed = (OverlaySettings)MemberwiseClone();
        dressed.FarbeHintergrund = design.FarbeHintergrund;
        dressed.FarbeRahmen = design.FarbeRahmen;
        dressed.FarbeText = design.FarbeText;
        dressed.FarbeUhr = design.FarbeUhr;
        var bar = Look.Brush(design.FarbeLeiste).Color;
        bar.A = Look.Brush(BarColor).Color.A;
        dressed.FarbeLeiste = bar.ToString();
        return dressed;
    }

    public const int MinSize = 75, MaxSize = 200;

    [JsonIgnore]
    public double OverlayScale => Math.Clamp(OverlayGroesse, MinSize, MaxSize) / 100.0;

    [JsonIgnore]
    public double BarScale => Math.Clamp(LeisteGroesse, MinSize, MaxSize) / 100.0;

    public OverlaySettings Clone() => JsonSerializer.Deserialize<OverlaySettings>(JsonSerializer.Serialize(this, Options), Options)!;

    public static string FilePath { get; } = Path.Combine(AppContext.BaseDirectory, "settings.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // "+" und Umlaute lesbar lassen
    };

    public static OverlaySettings Load()
    {
        if (File.Exists(FilePath))
            return JsonSerializer.Deserialize<OverlaySettings>(File.ReadAllText(FilePath), Options) ?? new();

        var defaults = new OverlaySettings();
        defaults.Save();
        return defaults;
    }

    /// <summary>Liest die Datei vorher neu ein, damit Änderungen aus dem Editor erhalten bleiben.</summary>
    public static void Update(Action<OverlaySettings> change)
    {
        var current = Load();
        change(current);
        current.Save();
    }

    private void Save() => File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
}
