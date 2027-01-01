using System.IO;
using System.Text.Json;

namespace Architect;

/// <summary>
/// Weiß, welche Einträge bei Bungie derselbe Raid oder Dungeon sind, zum Beispiel "Königsfall: Normal" und
/// "Königsfall: Großmeister". Die Liste wird je Spielversion einmal geladen und neben der EXE gespeichert.
/// </summary>
public class ActivityVariants
{
    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "Symbole", "aktivitaeten.json");

    public string Version { get; set; } = "";

    /// <summary>Name ohne Schwierigkeitsgrad zu jedem Raid und Dungeon.</summary>
    public Dictionary<uint, string> Names { get; set; } = [];

    /// <summary>Löst eine KeyNotFoundException aus, wenn die Aktivität unbekannt ist.</summary>
    public (string Name, HashSet<uint> Hashes) Of(uint hash)
    {
        var name = Names[hash];
        return (name, Names.Where(n => n.Value == name).Select(n => n.Key).ToHashSet());
    }

    public static async Task<ActivityVariants> LoadAsync(Func<string, Task<byte[]>> download, JsonElement manifest)
    {
        var version = manifest.GetProperty("version").GetString() ?? "";
        if (Read() is { } saved && saved.Version == version) return saved;

        // Immer die deutsche Liste: Die Namen dienen nur zum Vergleichen und werden nie angezeigt.
        var path = manifest.GetProperty("jsonWorldComponentContentPaths").GetProperty("de").GetProperty("DestinyActivityDefinition").GetString()!;
        var data = await download(path);
        var variants = await Task.Run(() => Parse(version, data)); // gut 10 MB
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

    private static ActivityVariants Parse(string version, byte[] data)
    {
        var result = new ActivityVariants { Version = version };
        using var json = JsonDocument.Parse(data);
        foreach (var entry in json.RootElement.EnumerateObject())
        {
            if (!IsRaidOrDungeon(entry.Value)) continue;
            var name = BaseName(entry.Value.GetProperty("displayProperties").GetProperty("name").GetString() ?? "");
            if (name.Length > 0) result.Names[uint.Parse(entry.Name)] = name;
        }
        return result;
    }

    /// <summary>Viele Einträge nennen nur den Typ oder nur den Modus, deshalb zählt beides.</summary>
    private static bool IsRaidOrDungeon(JsonElement activity) =>
        activity.TryGetProperty("activityTypeHash", out var type) && type.GetUInt32() is (2043403989 or 608898761) ||
        activity.TryGetProperty("activityModeTypes", out var modes) && modes.ValueKind == JsonValueKind.Array &&
        modes.EnumerateArray().Any(m => m.GetInt32() is BungieTracker.RaidMode or BungieTracker.DungeonMode);

    /// <summary>"Königsfall: Normal" und "Die ewige Wüste (Episch): Standard" ohne den Schwierigkeitsgrad.</summary>
    private static string BaseName(string name) => name.Split(':')[0].Split('(')[0].Trim();
}
