using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace Architect;

public record TrackerStats(int RaidsToday, int RaidsWeek, int DungeonsToday, int DungeonsWeek);

/// <summary>Der Raid oder Dungeon, in dem der Spieler gerade ist.</summary>
public record CurrentActivity(uint Hash, int Mode, DateTimeOffset Started);

/// <summary>Womit sich der Spieler gerade beschäftigt. Orbit steht auch für soziale Bereiche wie den Turm.</summary>
public enum PlayMode { Run, Orbit, Other }

/// <summary>
/// Was der Spieler gerade macht. Activity ist null, wenn er in keinem Raid oder Dungeon ist. Left ist dann der Beginn
/// dessen, was er stattdessen macht, zum Beispiel Orbit. Party ist der Einsatztrupp.
/// Known ist false, wenn Bungie gerade nichts über die Aktivität sagt. Das heißt nicht, dass sie zu Ende ist.
/// </summary>
public record PlayerStatus(bool Known, CurrentActivity? Activity, DateTimeOffset? Left, List<PartyMember> Party)
{
    /// <summary>Klasse des zuletzt gespielten Charakters: 0 Titan, 1 Jäger, 2 Warlock. Null, wenn Bungie sie nicht nennt.</summary>
    public int? Class { get; init; }

    public PlayMode Mode { get; init; } = PlayMode.Orbit;
}

/// <summary>
/// Ergebnis eines beendeten Runs. FromBeginning ist false, wenn an einem Checkpoint gestartet wurde, und null, wenn
/// der Bericht dazu nicht erreichbar ist.
/// </summary>
public record RunResult(bool Completed, TimeSpan Duration, bool? FromBeginning);

/// <summary>Fehlermeldung von Bungie. Der Text ist immer englisch und wird nicht angezeigt.</summary>
public class BungieException(int code, string message) : HttpRequestException(message)
{
    public int Code => code;

    public bool IsMaintenance => code == 5; // SystemDisabled

    /// <summary>Der Spieler zeigt seine Daten nicht öffentlich.</summary>
    public bool IsPrivate => code == 1665; // DestinyPrivacyRestriction
}

/// <summary>Liest Raid- und Dungeon-Daten über die offizielle Bungie-API.</summary>
public class BungieTracker(HttpClient http)
{
    private const string Root = "https://www.bungie.net/Platform/Destiny2/";
    private const string ReportRoot = "https://stats.bungie.net/Platform/Destiny2/Stats/PostGameCarnageReport/";
    public const int RaidMode = 4;
    public const int DungeonMode = 82;
    private const int SocialMode = 40;
    private const int PageSize = 100;
    private const int MaxReports = 30; // so viele schnellste Runs werden für die Bestzeit höchstens geprüft

    private readonly Dictionary<string, (int Type, string Id)> _players = [];
    private readonly Dictionary<(uint Hash, string Language), string> _activityNames = [];
    private readonly Dictionary<string, bool> _fromBeginning = []; // ändert sich nie, also nur einmal fragen
    private ActivityVariants? _variants;

    // ---------- Zähler ----------

    public async Task<TrackerStats> GetStatsAsync(string bungieName, string apiKey, DateTimeOffset now)
    {
        var today = new DateTimeOffset(now.Date, now.Offset);
        var week = WeekStart(now);
        var since = today < week ? today : week;

        var raids = await Completions(bungieName, apiKey, RaidMode, since);
        var dungeons = await Completions(bungieName, apiKey, DungeonMode, since);
        return new TrackerStats(
            raids.Count(t => t >= today), raids.Count(t => t >= week),
            dungeons.Count(t => t >= today), dungeons.Count(t => t >= week));
    }

    /// <summary>Letzter wöchentlicher Reset: Dienstag, 17:00 UTC.</summary>
    public static DateTimeOffset WeekStart(DateTimeOffset now)
    {
        var shifted = now.UtcDateTime.AddHours(-17);
        var daysSinceTuesday = ((int)shifted.DayOfWeek - (int)DayOfWeek.Tuesday + 7) % 7;
        return new DateTimeOffset(shifted.Date.AddDays(-daysSinceTuesday).AddHours(17), TimeSpan.Zero);
    }

    private async Task<List<DateTimeOffset>> Completions(string bungieName, string apiKey, int mode, DateTimeOffset since)
    {
        var found = new Dictionary<string, DateTimeOffset>();
        await foreach (var run in History(bungieName, apiKey, mode, since))
            if (IsCompleted(run)) found[InstanceId(run)] = Period(run);
        return found.Values.ToList();
    }

    // ---------- Aktuelle Aktivität und Bestzeit ----------

    public async Task<PlayerStatus> GetCurrentAsync(string bungieName, string apiKey)
    {
        var (type, id) = await FindPlayer(bungieName, apiKey);
        var profile = await Send(HttpMethod.Get, $"{type}/Profile/{id}/?components=200,204,1000", apiKey);
        return Activity(profile) with { Class = LastClass(profile) };
    }

    private static int? LastClass(JsonElement profile)
    {
        if (!profile.TryGetProperty("characters", out var component) || !component.TryGetProperty("data", out var characters)) return null;
        return characters.EnumerateObject().OrderByDescending(c => c.Value.GetProperty("dateLastPlayed").GetDateTimeOffset())
            .Select(c => (int?)c.Value.GetProperty("classType").GetInt32()).FirstOrDefault(c => c is >= 0 and <= 2);
    }

    private static PlayerStatus Activity(JsonElement profile)
    {
        if (!profile.TryGetProperty("characterActivities", out var component) ||
            !component.TryGetProperty("data", out var characters))
            return new PlayerStatus(false, null, null, []);

        DateTimeOffset? left = null;
        var doing = PlayMode.Orbit;
        foreach (var character in characters.EnumerateObject())
        {
            var hash = character.Value.GetProperty("currentActivityHash").GetUInt32();
            if (hash == 0) continue;

            var started = character.Value.GetProperty("dateActivityStarted").GetDateTimeOffset();
            List<int> modes = character.Value.TryGetProperty("currentActivityModeTypes", out var types) && types.ValueKind == JsonValueKind.Array
                ? types.EnumerateArray().Select(m => m.GetInt32()).ToList() : []; // leer im Orbit
            var mode = modes.FirstOrDefault(m => m is RaidMode or DungeonMode);
            if (mode != 0)
                return new PlayerStatus(true, new CurrentActivity(hash, mode, started), null, Party(profile)) { Mode = PlayMode.Run };
            if (left != null && started <= left) continue; // ein Charakter, der vorher gespielt wurde
            left = started;
            doing = modes.Count == 0 || modes.Contains(SocialMode) ? PlayMode.Orbit : PlayMode.Other;
        }
        return new PlayerStatus(true, null, left, []) { Mode = doing };
    }

    private static List<PartyMember> Party(JsonElement profile)
    {
        if (!profile.TryGetProperty("profileTransitoryData", out var component) ||
            !component.TryGetProperty("data", out var data) || !data.TryGetProperty("partyMembers", out var members))
            return []; // offline oder nicht öffentlich
        return members.EnumerateArray().Select(member => new PartyMember(
            member.GetProperty("membershipId").GetString()!,
            member.TryGetProperty("displayName", out var name) ? name.GetString() ?? "?" : "?")).ToList();
    }

    /// <summary>
    /// Schnellster geschaffter Run ab dem ersten Encounter. Checkpoint-Runs zählen nicht. Löst eine TextException aus,
    /// wenn sich das nicht prüfen lässt, weil die Berichte nicht erreichbar sind.
    /// </summary>
    public async Task<TimeSpan?> GetBestAsync(string bungieName, string apiKey, CurrentActivity activity)
    {
        var runs = new Dictionary<string, double>();
        await foreach (var run in History(bungieName, apiKey, activity.Mode, DateTimeOffset.MinValue))
            if (IsCompleted(run) && IsActivity(run, activity.Hash))
                runs[InstanceId(run)] = Seconds(run);

        foreach (var (instance, seconds) in runs.OrderBy(r => r.Value).Take(MaxReports))
            if (await StartedFromBeginning(instance, apiKey))
                return TimeSpan.FromSeconds(seconds);
        return null;
    }

    /// <summary>Sucht den beendeten Run in der Historie. Null, solange Bungie ihn noch nicht eingetragen hat.</summary>
    public async Task<RunResult?> FindRunAsync(string bungieName, string apiKey, CurrentActivity activity)
    {
        // Wer nachkommt, findet den Run mit früherem Beginn. Ein kurz davor abgebrochener Run zählt nicht, er war da schon vorbei.
        JsonElement? found = null;
        await foreach (var run in History(bungieName, apiKey, activity.Mode, activity.Started.AddHours(-12)))
            if (IsActivity(run, activity.Hash) && Period(run) < activity.Started.AddMinutes(5) &&
                Period(run).AddSeconds(Seconds(run)) > activity.Started && (found == null || Period(run) > Period(found.Value)))
                found = run;
        if (found is not { } match) return null;

        bool? fromBeginning = null;
        try
        {
            fromBeginning = await StartedFromBeginning(InstanceId(match), apiKey);
        }
        catch (TextException)
        {
            // Zeit und Abschluss stehen auch ohne den Bericht fest
        }
        return new RunResult(IsCompleted(match), TimeSpan.FromSeconds(Seconds(match)), fromBeginning);
    }

    /// <summary>
    /// Nur der Bericht zum Run verrät das. Er liegt auf einem eigenen Server, den manche Werbeblocker wegen seines
    /// Namens sperren. Dann gibt es eine TextException.
    /// </summary>
    private async Task<bool> StartedFromBeginning(string instanceId, string apiKey)
    {
        if (_fromBeginning.TryGetValue(instanceId, out var known)) return known;
        JsonElement report;
        try
        {
            report = await Send(HttpMethod.Get, $"{ReportRoot}{instanceId}/", apiKey);
        }
        catch (BungieException)
        {
            return false; // zu diesem Run gibt es keinen Bericht
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            throw new TextException("ErrorReports");
        }
        return _fromBeginning[instanceId] = report.TryGetProperty("activityWasStartedFromBeginning", out var value) &&
            value.ValueKind == JsonValueKind.True;
    }

    /// <summary>Der Name in der gewählten Sprache, sobald er geladen ist. Bis dahin nur "Raid" oder "Dungeon".</summary>
    public string NameOf(CurrentActivity activity) =>
        _activityNames.GetValueOrDefault((activity.Hash, Texts.Code)) ?? Texts.Get(activity.Mode == RaidMode ? "Raid" : "Dungeon");

    public async Task LoadNameAsync(CurrentActivity activity, string apiKey)
    {
        var language = Texts.Code;
        if (_activityNames.ContainsKey((activity.Hash, language))) return;
        var definition = await Send(HttpMethod.Get, $"Manifest/DestinyActivityDefinition/{activity.Hash}/?lc={language}", apiKey);
        if (definition.GetProperty("displayProperties").GetProperty("name").GetString() is { Length: > 0 } name)
            _activityNames[(activity.Hash, language)] = name;
    }

    // ---------- Abschlüsse der Mitspieler ----------

    /// <summary>Alle Schwierigkeitsgrade derselben Aktivität und ihr gemeinsamer Name.</summary>
    public async Task<(string Name, HashSet<uint> Hashes)> GetVariantsAsync(uint hash, string apiKey)
    {
        _variants ??= await ActivityVariants.LoadAsync(async path => path.StartsWith("/common/")
            ? await http.GetByteArrayAsync("https://www.bungie.net" + path) : throw new FormatException("Unerwartete Adresse."),
            await Send(HttpMethod.Get, "https://www.bungie.net/Platform/Destiny2/Manifest/", apiKey));
        return _variants.Of(hash);
    }

    /// <summary>Wie oft der Spieler eine dieser Aktivitäten geschafft hat, auch mit inzwischen gelöschten Charakteren.</summary>
    public async Task<int> GetClearsAsync(string playerId, HashSet<uint> hashes, string apiKey)
    {
        var linked = await Send(HttpMethod.Get, $"-1/Profile/{playerId}/LinkedProfiles/", apiKey);
        var type = linked.GetProperty("profiles").EnumerateArray()
            .Where(p => p.GetProperty("membershipId").GetString() == playerId)
            .Select(p => (int?)p.GetProperty("membershipType").GetInt32()).FirstOrDefault()
            ?? throw new TextException("ErrorPlayer");

        var account = await Send(HttpMethod.Get, $"{type}/Account/{playerId}/Stats/?groups=General", apiKey);
        var clears = 0;
        foreach (var character in account.GetProperty("characters").EnumerateArray())
        {
            var id = character.GetProperty("characterId").GetString();
            var stats = await Send(HttpMethod.Get, $"{type}/Account/{playerId}/Character/{id}/Stats/AggregateActivityStats/", apiKey);
            if (!stats.TryGetProperty("activities", out var activities)) continue; // Charakter ohne Aktivitäten
            clears += activities.EnumerateArray().Where(a => hashes.Contains(a.GetProperty("activityHash").GetUInt32()))
                .Sum(a => (int)Value(a, "activityCompletions"));
        }
        return clears;
    }

    /// <summary>Das Originalsymbol für Raid oder Dungeon als PNG.</summary>
    public async Task<byte[]> GetModeIconAsync(int mode, string apiKey)
    {
        var hash = mode == RaidMode ? 2043403989 : 608898761; // Einträge in DestinyActivityModeDefinition
        var definition = await Send(HttpMethod.Get, $"Manifest/DestinyActivityModeDefinition/{hash}/", apiKey);
        var path = definition.GetProperty("displayProperties").GetProperty("icon").GetString() ?? "";
        if (!path.StartsWith("/common/")) throw new FormatException("Unerwartete Bildadresse.");
        return await http.GetByteArrayAsync("https://www.bungie.net" + path);
    }

    // ---------- Spieler und Historie ----------

    /// <summary>Löst eine TextException aus, wenn der Name nicht passt.</summary>
    public static (string Name, int Code) ParseName(string bungieName)
    {
        var split = bungieName.LastIndexOf('#');
        if (split < 1 || !int.TryParse(bungieName[(split + 1)..], out var code))
            throw new TextException("ErrorName");
        return (bungieName[..split], code);
    }

    private async Task<(int Type, string Id)> FindPlayer(string bungieName, string apiKey)
    {
        if (_players.TryGetValue(bungieName, out var known)) return known;

        var (name, code) = ParseName(bungieName);
        var players = await Send(HttpMethod.Post, "SearchDestinyPlayerByBungieName/-1/", apiKey,
            new { displayName = name, displayNameCode = code });
        foreach (var player in players.EnumerateArray())
        {
            // Bei Cross-Save zählt nur das Konto, auf das umgeleitet wird.
            var type = player.GetProperty("membershipType").GetInt32();
            var crossSave = player.GetProperty("crossSaveOverride").GetInt32();
            if (crossSave == 0 || crossSave == type)
                return _players[bungieName] = (type, player.GetProperty("membershipId").GetString()!);
        }
        throw new TextException("ErrorPlayer");
    }

    /// <summary>Alle Runs eines Modus seit einem Zeitpunkt, je Charakter die neuesten zuerst.</summary>
    private async IAsyncEnumerable<JsonElement> History(string bungieName, string apiKey, int mode, DateTimeOffset since)
    {
        var (type, id) = await FindPlayer(bungieName, apiKey);
        var profile = await Send(HttpMethod.Get, $"{type}/Profile/{id}/?components=200", apiKey);
        if (!profile.GetProperty("characters").TryGetProperty("data", out var characters))
            throw new TextException("ErrorPrivate");

        foreach (var character in characters.EnumerateObject())
        {
            for (var page = 0; ; page++)
            {
                var history = await Send(HttpMethod.Get,
                    $"{type}/Account/{id}/Character/{character.Name}/Stats/Activities/?mode={mode}&count={PageSize}&page={page}",
                    apiKey);
                if (!history.TryGetProperty("activities", out var activities)) break;

                var reachedOld = false;
                foreach (var run in activities.EnumerateArray())
                {
                    if (Period(run) < since) { reachedOld = true; break; }
                    yield return run;
                }
                if (reachedOld || activities.GetArrayLength() < PageSize) break;
            }
        }
    }

    private static DateTimeOffset Period(JsonElement run) => run.GetProperty("period").GetDateTimeOffset();

    private static string InstanceId(JsonElement run) =>
        run.GetProperty("activityDetails").GetProperty("instanceId").GetString()!;

    private static bool IsActivity(JsonElement run, uint hash)
    {
        var details = run.GetProperty("activityDetails");
        return details.GetProperty("referenceId").GetUInt32() == hash ||
               details.GetProperty("directorActivityHash").GetUInt32() == hash;
    }

    private static bool IsCompleted(JsonElement run) =>
        Value(run, "completed") == 1 && Value(run, "completionReason") == 0;

    private static double Seconds(JsonElement run) => Value(run, "activityDurationSeconds");

    private static double Value(JsonElement run, string name) =>
        run.GetProperty("values").GetProperty(name).GetProperty("basic").GetProperty("value").GetDouble();

    private async Task<JsonElement> Send(HttpMethod method, string path, string apiKey, object? body = null)
    {
        var url = path.StartsWith("https://") ? path : Root + path;
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("X-API-Key", apiKey);
        if (body != null) request.Content = JsonContent.Create(body);

        using var response = await http.SendAsync(request);
        JsonElement json;
        try
        {
            json = await response.Content.ReadFromJsonAsync<JsonElement>();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new HttpRequestException(null, null, response.StatusCode); // zum Beispiel eine HTML-Seite
        }
        if (json.GetProperty("ErrorCode").GetInt32() != 1)
            throw new BungieException(json.GetProperty("ErrorCode").GetInt32(), json.GetProperty("Message").GetString() ?? "");
        return json.GetProperty("Response");
    }
}
