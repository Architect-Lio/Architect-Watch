namespace Architect;

/// <summary>Verfolgt einen Raid oder Dungeon vom Start bis zum Ergebnis und vergleicht mit der Bestzeit.</summary>
public class RunWatcher(BungieTracker tracker, string bungieName, string apiKey)
{
    // So lange wird nach dem Ende auf den Eintrag in der Historie gewartet.
    private static readonly TimeSpan ResultTimeout = TimeSpan.FromMinutes(10);

    private CurrentActivity? _current;
    private CurrentActivity? _finished;
    private DateTimeOffset _finishedAt;
    private TimeSpan? _best;
    private bool _bestLoaded;
    private (CurrentActivity Activity, RunResult Run)? _done;

    /// <summary>Kommt bei jeder Abfrage, noch bevor die Bestzeit geladen ist.</summary>
    public event Action<CurrentActivity?, List<PartyMember>>? Seen;

    /// <summary>Fragt Bungie einmal ab. Gibt true zurück, wenn gerade ein Run abgeschlossen wurde.</summary>
    public async Task<bool> PollAsync(DateTimeOffset now)
    {
        var (activity, party) = await tracker.GetCurrentAsync(bungieName, apiKey);
        Seen?.Invoke(activity, party);

        if (activity != null)
        {
            var sameRun = activity == _current || activity == _finished;
            _current = activity;
            _finished = null;
            _done = null;
            if (!sameRun)
            {
                _best = null;
                _bestLoaded = false;
                _best = await tracker.GetBestAsync(bungieName, apiKey, activity);
                _bestLoaded = true;
            }
            return false;
        }

        if (_current != null)
        {
            _finished = _current;
            _finishedAt = now;
            _current = null;
        }
        if (_finished == null) return false;

        var run = await tracker.FindRunAsync(bungieName, apiKey, _finished);
        if (run == null)
        {
            if (now - _finishedAt > ResultTimeout) _finished = null;
            return false;
        }

        _done = run.Completed ? (_finished, run) : null;
        _finished = null;
        return run.Completed;
    }

    /// <summary>True, wenn es weder einen laufenden Run noch ein Ergebnis gibt.</summary>
    public bool IsIdle => _current == null && _finished == null && _done == null;

    /// <summary>Der Text für das Overlay.</summary>
    public string Text(DateTimeOffset now)
    {
        if (_current != null)
        {
            var elapsed = now - _current.Started;
            return $"{_current.Name}\n{Format(elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed)} · {BestText()}";
        }
        if (_finished != null) return $"{_finished.Name}\nErgebnis wird geladen …";
        return _done is { } done ? Describe(done.Activity.Name, done.Run) : "Kein Raid oder Dungeon aktiv";
    }

    /// <summary>Dasselbe für die Leiste mit Symbolen statt Wörtern. Leer, wenn nichts läuft.</summary>
    public List<BarInfo> BarInfos(DateTimeOffset now)
    {
        var best = _best is { } time ? Format(time) : "–";
        if (_current != null)
        {
            var elapsed = now - _current.Started;
            return
            [
                BarSymbols.ForMode(_current.Mode, $"{_current.Name}  {Format(elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed)}"),
                new(BarSymbols.Best, best),
            ];
        }
        if (_finished != null) return [BarSymbols.ForMode(_finished.Mode, $"{_finished.Name}  …")];
        if (_done is not { } done) return [];

        return
        [
            BarSymbols.ForMode(done.Activity.Mode, done.Activity.Name),
            new(BarSymbols.Done, Format(done.Run.Duration)),
            !done.Run.FromBeginning ? new(BarSymbols.Checkpoint, "Checkpoint")
                : IsNewBest(done.Run) ? new(BarSymbols.Best, "Neu!")
                : new(BarSymbols.Best, best),
        ];
    }

    private bool IsNewBest(RunResult run) => _bestLoaded && (_best == null || run.Duration < _best);

    private string Describe(string name, RunResult run)
    {
        var time = $"{name} geschafft\n{Format(run.Duration)}";
        if (!run.FromBeginning) return $"{time} · ab Checkpoint";
        if (IsNewBest(run)) return $"{time} · neue Bestzeit!";
        return $"{time} · {BestText()}";
    }

    private string BestText() => _best is { } best ? $"Bestzeit {Format(best)}" : "Bestzeit –";

    private static string Format(TimeSpan time) => $"{(int)time.TotalHours}:{time:mm\\:ss}";
}
