using System.Net.Http;
using System.Text.Json;

namespace Architect;

public enum RankState { Waiting, Ready, Private, NotFound, Failed }

/// <summary>Ergebnis eines Spielers. SeenRuns ist gesetzt, wenn sein Verlauf zu lang ist und nur die neuesten Runs zählen.</summary>
public record RankResult(string Player, RankState State, TimeSpan? Best = null, int Clears = 0, int? SeenRuns = null, bool ReportsMissing = false);

/// <summary>
/// Vergleicht Bestzeiten und Abschlüsse. Für alle gilt dasselbe wie für die Bestzeit im Overlay: nur geschaffte Runs
/// ab dem Anfang, je Schwierigkeitsgrad. Was geladen ist, bleibt bis zum Schließen des Fensters im Speicher.
/// </summary>
public class Leaderboard(BungieTracker tracker, string apiKey)
{
    private readonly Dictionary<string, Dictionary<uint, int>> _clears = [];
    private readonly Dictionary<(string Player, int Mode), PastRuns> _runs = [];
    private readonly SemaphoreSlim _limit = new(2); // höchstens zwei Spieler gleichzeitig, das schont Bungie

    public bool IsLoaded(IEnumerable<string> players, int mode) =>
        players.All(p => _clears.ContainsKey(p) && _runs.ContainsKey((p, mode)));

    /// <summary>Meldet jeden Spieler, sobald er fertig ist. Fehler eines Spielers betreffen die anderen nicht.</summary>
    public Task LoadAsync(IEnumerable<string> players, int mode, HashSet<uint> hashes, Action<RankResult> done, CancellationToken cancel) =>
        Task.WhenAll(players.Select(async player =>
        {
            await _limit.WaitAsync(cancel);
            try
            {
                done(await Load(player, mode, hashes, cancel));
            }
            finally
            {
                _limit.Release();
            }
        }));

    private async Task<RankResult> Load(string player, int mode, HashSet<uint> hashes, CancellationToken cancel)
    {
        try
        {
            if (!_clears.TryGetValue(player, out var clears))
                _clears[player] = clears = await tracker.GetClearCountsAsync(player, apiKey, cancel);
            if (!_runs.TryGetValue((player, mode), out var runs))
                _runs[(player, mode)] = runs = await tracker.GetPastRunsAsync(player, apiKey, mode, false, cancel);

            var result = new RankResult(player, RankState.Ready, null, clears.Where(c => hashes.Contains(c.Key)).Sum(c => c.Value),
                runs.Cut ? runs.Seen : null);
            try
            {
                var fastest = runs.Clears.Where(r => hashes.Contains(r.Hash) || hashes.Contains(r.Reference)).OrderBy(r => r.Duration);
                return result with { Best = (await tracker.FirstFromBeginningAsync(fastest, apiKey, cancel)).Run?.Duration };
            }
            catch (TextException)
            {
                return result with { ReportsMissing = true };
            }
        }
        catch (BungieException ex) when (ex.IsPrivate)
        {
            return new RankResult(player, RankState.Private);
        }
        catch (TextException ex)
        {
            return new RankResult(player, ex.Message == "ErrorPrivate" ? RankState.Private : RankState.NotFound);
        }
        catch (Exception ex) when (!cancel.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or JsonException
            or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            cancel.ThrowIfCancellationRequested();
            return new RankResult(player, RankState.Failed);
        }
    }
}
