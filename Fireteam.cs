using System.Net.Http;
using System.Text.Json;

namespace Architect;

/// <summary>Ein Mitspieler im Einsatztrupp. Der Name wird nur angezeigt und nie gespeichert.</summary>
public record PartyMember(string Id, string Name);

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
    private readonly SemaphoreSlim _limit = new(2); // höchstens zwei Spieler gleichzeitig, das schont Bungie
    private string _shown = "";
    private DateTime _failedAt;

    public List<ClearRow> Rows { get; private set; } = [];

    /// <summary>Die Zeilen haben sich geändert.</summary>
    public event Action? Changed;

    /// <summary>Fragt nur etwas ab, wenn die Aktivität neu ist, sich der Trupp geändert hat oder etwas fehlgeschlagen ist.</summary>
    public async Task UpdateAsync(CurrentActivity? activity, List<PartyMember> party)
    {
        if (activity == null || party.Count == 0)
        {
            // Bungie meldet den Trupp manchmal kurz nicht. Ohne Aktivität ist die Liste aber überholt.
            if (activity == null && _shown.Length > 0) Show("", []);
            return;
        }
        var key = $"{activity.Hash}:{string.Join(",", party.Select(p => p.Id).Order())}";
        var retry = _failedAt != default && DateTime.UtcNow - _failedAt > RetryAfter;
        if (key == _shown && !retry) return;
        _failedAt = default;

        Show(key, party.Select(p => new ClearRow(p.Name, "…")).ToList());
        HashSet<uint> variants;
        string name;
        try
        {
            (name, variants) = await tracker.GetVariantsAsync(activity.Hash, apiKey);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _failedAt = DateTime.UtcNow;
            if (key == _shown) Show(key, party.Select(p => new ClearRow(p.Name, "–")).ToList());
            return;
        }
        await Task.WhenAll(party.Select((player, index) => Load(key, index, player, name, variants)));
    }

    private async Task Load(string key, int index, PartyMember player, string activity, HashSet<uint> variants)
    {
        if (!_known.TryGetValue((player.Id, activity), out var text))
        {
            await _limit.WaitAsync();
            try
            {
                if (key != _shown) return; // Trupp oder Aktivität haben sich inzwischen geändert
                text = $"{await tracker.GetClearsAsync(player.Id, variants, apiKey)}×";
                _known[(player.Id, activity)] = text;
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
        if (key != _shown) return;
        var rows = Rows.ToList();
        rows[index] = new ClearRow(player.Name, text);
        Show(key, rows);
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
