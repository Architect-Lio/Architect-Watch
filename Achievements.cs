using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Architect;

/// <summary>Ein Abzeichen. Key ist der Name des Textes, Id steht in der gespeicherten Datei und darf sich nie ändern.</summary>
public record Badge(string Id, string Icon, string Key, int Target);

/// <summary>Stand eines Abzeichens. Value ist null, wenn die Daten dafür gerade fehlen. Earned ist der Tag, an dem Architect es bemerkt hat.</summary>
public record BadgeState(Badge Badge, int? Value, DateTime? Earned);

/// <summary>
/// Berechnet Erfolge aus dem, was Bungie über die Runs verrät. Gemerkt wird nur, was erreicht ist, ohne Namen und
/// Kontonummer.
/// </summary>
public class Achievements(BungieTracker tracker, string apiKey)
{
    private const string Shield = "\uEA18", Lock = "\uE72E", Star = "\uE735", Layers = "\uE81E", Heart = "\uEB52", Watch = "\uE916", Day = "\uE787";

    public const string Icon = "\uEB95";

    public static readonly Badge[] All =
    [
        new("raids-10", Shield, "BadgeRaids", 10), new("raids-50", Shield, "BadgeRaids", 50),
        new("raids-100", Shield, "BadgeRaids", 100), new("raids-250", Shield, "BadgeRaids", 250), new("raids-500", Shield, "BadgeRaids", 500),
        new("dungeons-10", Lock, "BadgeDungeons", 10), new("dungeons-50", Lock, "BadgeDungeons", 50),
        new("dungeons-100", Lock, "BadgeDungeons", 100), new("dungeons-250", Lock, "BadgeDungeons", 250),
        new("gleich-50", Star, "BadgeSame", 50), new("gleich-100", Star, "BadgeSame", 100),
        new("raids-verschieden-5", Layers, "BadgeRaidKinds", 5), new("raids-verschieden-10", Layers, "BadgeRaidKinds", 10),
        new("dungeons-verschieden-5", Layers, "BadgeDungeonKinds", 5), new("dungeons-verschieden-10", Layers, "BadgeDungeonKinds", 10),
        new("raid-ohne-tod", Heart, "BadgeRaidAlive", 1), new("dungeon-ohne-tod", Heart, "BadgeDungeonAlive", 1),
        new("raid-stunde", Watch, "BadgeRaidHour", 1),
        new("bestzeit", Watch, "BadgeBest", 1),
        new("tag-3", Day, "BadgeDay", 3), new("tag-5", Day, "BadgeDay", 5),
    ];

    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "Symbole", "erfolge.json");

    /// <summary>Was zu einem Spieler gemerkt ist. Checked sind die Abzeichen, deren Stand schon einmal bekannt war.</summary>
    public class Record
    {
        public Dictionary<string, DateTime> Earned { get; set; } = [];
        public HashSet<string> Checked { get; set; } = [];
    }

    /// <summary>True, wenn für den Spieler schon einmal alles eingetragen wurde.</summary>
    public static bool IsKnown(string bungieName) => Read().ContainsKey(KeyOf(bungieName));

    /// <summary>
    /// Holt den Stand von Bungie und merkt sich Neues. Fresh sind Abzeichen, die seit dem letzten Mal dazugekommen sind.
    /// Was beim ersten Nachsehen schon erreicht war, gehört nicht dazu. beatBest heißt, dass der letzte Run die
    /// bisherige Bestzeit geschlagen hat.
    /// </summary>
    public async Task<(List<BadgeState> States, List<Badge> Fresh)> UpdateAsync(string bungieName, CancellationToken cancel, bool beatBest = false)
    {
        var records = Read();
        var record = records.GetValueOrDefault(KeyOf(bungieName)) ?? new Record();
        var values = await Values(bungieName, record, cancel);
        values["bestzeit"] = beatBest || record.Earned.ContainsKey("bestzeit") ? 1 : 0;

        var fresh = new List<Badge>();
        foreach (var badge in All)
        {
            if (values[badge.Id] is not { } value) continue;
            if (value >= badge.Target && record.Earned.TryAdd(badge.Id, DateTime.Today) && record.Checked.Contains(badge.Id)) fresh.Add(badge);
            record.Checked.Add(badge.Id);
        }
        records[KeyOf(bungieName)] = record;
        Save(records);
        return (All.Select(b => new BadgeState(b, values[b.Id], record.Earned.TryGetValue(b.Id, out var day) ? day : null)).ToList(), fresh);
    }

    private async Task<Dictionary<string, int?>> Values(string name, Record record, CancellationToken cancel)
    {
        var groups = await tracker.GetGroupsAsync(apiKey);
        var counts = await tracker.GetClearCountsAsync(name, apiKey, cancel);
        var clears = groups.Select(g => (g.Mode, Count: g.Levels.SelectMany(l => l.Hashes).Sum(h => counts.GetValueOrDefault(h)))).ToList();
        int Sum(int mode) => clears.Where(c => c.Mode == mode).Sum(c => c.Count);
        int Kinds(int mode) => clears.Count(c => c.Mode == mode && c.Count > 0);

        var raids = (await tracker.GetPastRunsAsync(name, apiKey, BungieTracker.RaidMode, true, cancel)).Clears;
        var dungeons = (await tracker.GetPastRunsAsync(name, apiKey, BungieTracker.DungeonMode, true, cancel)).Clears;
        var day = raids.Concat(dungeons).GroupBy(r => (r.Start + r.Duration).LocalDateTime.Date).Select(d => d.Count()).DefaultIfEmpty().Max();

        // Diese drei gelten nur für ganze Runs, nicht ab Checkpoint.
        var alive = (List<PastRun> runs) => runs.Where(r => r.Deaths == 0 && r.FromStart).OrderByDescending(r => r.Start);
        var hour = raids.Where(r => r.FromStart && r.Duration < TimeSpan.FromHours(1)).OrderBy(r => r.Duration);

        var values = new Dictionary<string, int?>
        {
            ["raid-ohne-tod"] = await Whole("raid-ohne-tod", alive(raids)),
            ["dungeon-ohne-tod"] = await Whole("dungeon-ohne-tod", alive(dungeons)),
            ["raid-stunde"] = await Whole("raid-stunde", hour),
        };
        foreach (var badge in All.Where(b => !values.ContainsKey(b.Id)))
            values[badge.Id] = badge.Key switch
            {
                "BadgeRaids" => Sum(BungieTracker.RaidMode),
                "BadgeDungeons" => Sum(BungieTracker.DungeonMode),
                "BadgeSame" => clears.Select(c => c.Count).DefaultIfEmpty().Max(),
                "BadgeRaidKinds" => Kinds(BungieTracker.RaidMode),
                "BadgeDungeonKinds" => Kinds(BungieTracker.DungeonMode),
                _ => day,
            };
        return values;

        async Task<int?> Whole(string id, IEnumerable<PastRun> runs)
        {
            if (record.Earned.ContainsKey(id)) return 1; // schon bewiesen, das spart Abfragen
            try
            {
                var (run, complete) = await tracker.FirstFromBeginningAsync(runs, apiKey, cancel);
                return run != null ? 1 : complete ? 0 : null;
            }
            catch (TextException)
            {
                return null; // die Berichte sind nicht erreichbar
            }
        }
    }

    private static string KeyOf(string bungieName) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(bungieName.ToLowerInvariant())))[..16];

    private static Dictionary<string, Record> Read()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, Record>>(File.ReadAllText(FilePath)) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private static void Save(Dictionary<string, Record> records)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(records));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nicht gemerkt: Beim nächsten Mal wird alles wieder still eingetragen
        }
    }
}
