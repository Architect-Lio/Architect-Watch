using System.Net.Http;
using System.Text.Json;

namespace Architect;

/// <summary>Ein Mitspieler im Einsatztrupp.</summary>
public record PartyMember(string Id);

/// <summary>Eine Zeile der Anzeige: "12×", "privat", "–" bei Fehlern oder "…", solange geladen wird.</summary>
public record ClearRow(string Name, string Clears)
{
    /// <summary>Steht für ein verborgenes Profil und wird erst beim Anzeigen übersetzt.</summary>
    public const string Private = "private";

    public string Text => Clears == Private ? Texts.Get("Private") : Clears;
}

/// <summary>Zeigt, wie oft jeder im Einsatztrupp den laufenden Raid oder Dungeon schon geschafft hat.</summary>
public class Fireteam(BungieTracker tracker, string apiKey)
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);

    // Je Spieler und Aktivität nur einmal abfragen, solange Architect läuft
    private readonly Dictionary<(string Player, string Activity), string> _known = [];
    private readonly Dictionary<string, (int Type, string Name)> _players = []; // nur im Arbeitsspeicher, nie gespeichert
    private readonly SemaphoreSlim _limit = new(2); // höchstens zwei Spieler gleichzeitig, das schont Bungie
    private string _shown = "";
    private DateTime _failedAt;
    private int _missing;

    /// <summary>In der laufenden Aktivität meldet Bungie dauerhaft keinen Trupp.</summary>
    public bool Hidden { get; private set; }

    public List<ClearRow> Rows { get; private set; } = [];

    /// <summary>Die Zeilen haben sich geändert.</summary>
    public event Action? Changed;

    /// <summary>Fragt nur etwas ab, wenn die Aktivität neu ist, sich der Trupp geändert hat oder etwas fehlgeschlagen ist.</summary>
    public async Task UpdateAsync(CurrentActivity? activity, List<PartyMember> party)
    {
        if (activity == null || party.Count == 0)
        {
            // Bungie meldet den Trupp manchmal kurz nicht. Ohne Aktivität ist die Liste aber überholt.
            _missing = activity == null ? 0 : _missing + 1;
            var hidden = _missing > 1 && Rows.Count == 0;
            if (activity == null && _shown.Length > 0 || hidden != Hidden)
            {
                Hidden = hidden;
                Show("", []);
            }
            return;
        }
        (_missing, Hidden) = (0, false);
        var key = $"{activity.Hash}:{string.Join(",", party.Select(p => p.Id).Order())}";
        var retry = _failedAt != default && DateTime.UtcNow - _failedAt > RetryAfter;
        if (key == _shown && !retry) return;
        _failedAt = default;

        Show(key, party.Select((p, index) => new ClearRow(NameOf(p, index, "…"), "…")).ToList());
        HashSet<uint> variants;
        string name;
        try
        {
            (name, variants) = await tracker.GetVariantsAsync(activity.Hash, apiKey);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _failedAt = DateTime.UtcNow;
            (name, variants) = ("", []); // dann wenigstens die Namen
        }
        await Task.WhenAll(party.Select((player, index) => Load(key, index, player, name, variants)));
    }

    /// <summary>Kennt Bungie keinen Namen, steht dort "Hüter 1" und so weiter.</summary>
    private string NameOf(PartyMember player, int index, string? unknown = null) =>
        _players.TryGetValue(player.Id, out var found) && found.Name.Length > 0 ? found.Name : unknown ?? Texts.Get("Guardian", index + 1);

    private void Change(string key, int index, ClearRow row)
    {
        if (key != _shown) return; // Trupp oder Aktivität haben sich inzwischen geändert
        var rows = Rows.ToList();
        rows[index] = row;
        Show(key, rows);
    }

    private async Task Load(string key, int index, PartyMember player, string activity, HashSet<uint> variants)
    {
        if (!_known.TryGetValue((player.Id, activity), out var text))
        {
            await _limit.WaitAsync();
            try
            {
                if (key != _shown) return;
                if (!_players.TryGetValue(player.Id, out var found))
                {
                    _players[player.Id] = found = await tracker.GetPlayerAsync(player.Id, apiKey);
                    Change(key, index, new ClearRow(NameOf(player, index), "…"));
                }
                if (activity.Length == 0) text = "–"; // welche Aktivitäten zählen, ließ sich nicht laden
                else _known[(player.Id, activity)] = text = $"{await tracker.GetClearsAsync(found.Type, player.Id, variants, apiKey)}×";
            }
            catch (BungieException ex) when (ex.IsPrivate)
            {
                text = _known[(player.Id, activity)] = ClearRow.Private;
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                text = "–";
                _failedAt = DateTime.UtcNow;
            }
            finally
            {
                _limit.Release();
            }
        }
        Change(key, index, new ClearRow(NameOf(player, index), text));
    }

    private void Show(string key, List<ClearRow> rows)
    {
        _shown = key;
        Rows = rows;
        Changed?.Invoke();
    }

    /// <summary>Nach dem Ende eines Runs stimmen die Zahlen nicht mehr.</summary>
    public void Forget() => _known.Clear();

    private static bool IsExpected(Exception ex) => ex is HttpRequestException or OperationCanceledException or JsonException
        or InvalidOperationException or TextException or KeyNotFoundException or FormatException or System.IO.IOException;
}
