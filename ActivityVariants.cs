using System.IO;
using System.Text.Json;

namespace Architect;

/// <summary>Ein Raid oder Dungeon mit allen Schwierigkeitsgraden.</summary>
public record ActivityGroup(string Key, int Mode, string Name, List<ActivityLevel> Levels);

/// <summary>Ein Schwierigkeitsgrad. Der Name ist leer, wenn es der übliche ist.</summary>
public record ActivityLevel(string Name, HashSet<uint> Hashes);

/// <summary>
/// Weiß, welche Einträge bei Bungie derselbe Raid oder Dungeon sind, zum Beispiel "Königsfall: Normal" und
/// "Königsfall: Großmeister". Die Liste wird je Spielversion einmal geladen und neben der EXE gespeichert.
/// </summary>
public class ActivityVariants
{
    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "Symbole", "aktivitaeten.json");

    // Zusammenstellungen alter Bosse, kein eigener Raid
    private static readonly string[] Medleys = ["Pantheon", "Das Pantheon", "Empfohlene Zugabe", "Empfohlene Reprise"];

    // So heißt bei Bungie der übliche Schwierigkeitsgrad, auf Deutsch und Englisch gleich
    private static readonly string[] Usual = ["", "Standard", "Normal"];

    public string Version { get; set; } = "";

    /// <summary>Deutscher Name ohne Schwierigkeitsgrad zu jedem Raid und Dungeon. Dient zum Vergleichen, nicht zum Anzeigen.</summary>
    public Dictionary<uint, string> Names { get; set; } = [];

    public Dictionary<uint, int> Modes { get; set; } = [];

    /// <summary>Vollständige Namen je Sprache. Eine Sprache wird erst geladen, wenn sie gebraucht wird.</summary>
    public Dictionary<string, Dictionary<uint, string>> Titles { get; set; } = [];

    /// <summary>Löst eine KeyNotFoundException aus, wenn die Aktivität unbekannt ist.</summary>
    public (string Name, HashSet<uint> Hashes) Of(uint hash)
    {
        var name = Names[hash];
        return (name, Names.Where(n => n.Value == name).Select(n => n.Key).ToHashSet());
    }

    /// <summary>Alle Raids und Dungeons in einer geladenen Sprache, alphabetisch.</summary>
    public List<ActivityGroup> Groups(string language)
    {
        var titles = Titles[language];
        return Names.Where(n => !Medleys.Contains(n.Value)).GroupBy(n => n.Value, n => n.Key).Select(group =>
        {
            var levels = group.GroupBy(hash => Level(titles.GetValueOrDefault(hash, "")))
                .Select(l => new ActivityLevel(l.Key, l.ToHashSet())).OrderBy(l => l.Name, StringComparer.CurrentCulture).ToList();
            var mode = group.Any(hash => Modes.GetValueOrDefault(hash) == BungieTracker.RaidMode) ? BungieTracker.RaidMode : BungieTracker.DungeonMode;
            var name = group.Select(hash => BaseName(titles.GetValueOrDefault(hash, ""))).FirstOrDefault(n => n.Length > 0) ?? group.Key;
            return new ActivityGroup(group.Key, mode, name, levels);
        }).OrderBy(g => g.Name, StringComparer.CurrentCulture).ToList();
    }

    public static async Task<ActivityVariants> LoadAsync(Func<string, Task<byte[]>> download, JsonElement manifest, string language)
    {
        var version = manifest.GetProperty("version").GetString() ?? "";
        var variants = Read() is { } saved && saved.Version == version && saved.Modes.Count > 0 ? saved : new ActivityVariants { Version = version };
        var changed = false;
        foreach (var needed in new[] { "de", language }.Distinct().Where(l => !variants.Titles.ContainsKey(l)))
        {
            var path = manifest.GetProperty("jsonWorldComponentContentPaths").GetProperty(needed).GetProperty("DestinyActivityDefinition").GetString()!;
            var data = await download(path);
            await Task.Run(() => variants.Add(needed, data)); // gut 10 MB
            changed = true;
        }
        if (!changed) return variants;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            await File.WriteAllTextAsync(FilePath, JsonSerializer.Serialize(variants));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nicht gespeichert: Beim nächsten Start wird eben neu geladen
        }
        return variants;
    }

    private static ActivityVariants? Read()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<ActivityVariants>(File.ReadAllText(FilePath)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private void Add(string language, byte[] data)
    {
        var titles = new Dictionary<uint, string>();
        using var json = JsonDocument.Parse(data);
        foreach (var entry in json.RootElement.EnumerateObject())
        {
            var mode = ModeOf(entry.Value);
            if (mode == 0) continue;
            var title = entry.Value.GetProperty("displayProperties").GetProperty("name").GetString() ?? "";
            if (BaseName(title).Length == 0) continue;
            var hash = uint.Parse(entry.Name);
            titles[hash] = title;
            if (language != "de") continue;
            Names[hash] = BaseName(title);
            Modes[hash] = mode;
        }
        Titles[language] = titles;
    }

    /// <summary>Viele Einträge nennen nur den Typ oder nur den Modus, deshalb zählt beides. 0 = weder Raid noch Dungeon.</summary>
    private static int ModeOf(JsonElement activity)
    {
        var type = activity.TryGetProperty("activityTypeHash", out var hash) ? hash.GetUInt32() : 0;
        List<int> modes = activity.TryGetProperty("activityModeTypes", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(m => m.GetInt32()).ToList() : [];
        return type == 2043403989 || modes.Contains(BungieTracker.RaidMode) ? BungieTracker.RaidMode
            : type == 608898761 || modes.Contains(BungieTracker.DungeonMode) ? BungieTracker.DungeonMode : 0;
    }

    /// <summary>"Königsfall: Normal" und "Die ewige Wüste (Episch): Standard" ohne den Schwierigkeitsgrad.</summary>
    private static string BaseName(string name) => name.Split(':')[0].Split('(')[0].Trim();

    /// <summary>"Großmeister" oder "Episch · Wettkampf", leer beim üblichen Schwierigkeitsgrad.</summary>
    private static string Level(string name) => string.Join(" · ", name[BaseName(name).Length..]
        .Split([':', '(', ')'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(part => !Usual.Contains(part)));
}
