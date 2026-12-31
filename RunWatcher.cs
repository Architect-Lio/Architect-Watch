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
    private string _result = "";

    /// <summary>Fragt Bungie einmal ab. Gibt true zurück, wenn gerade ein Run abgeschlossen wurde.</summary>
    public async Task<bool> PollAsync(DateTimeOffset now)
    {
        var activity = await tracker.GetCurrentAsync(bungieName, apiKey);

        if (activity != null)
        {
            var sameRun = activity == _current || activity == _finished;
            _current = activity;
            _finished = null;
            _result = "";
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

        _result = run.Completed ? Describe(_finished.Name, run) : "";
        _finished = null;
        return run.Completed;
    }

    /// <summary>True, wenn es weder einen laufenden Run noch ein Ergebnis gibt.</summary>
    public bool IsIdle => _current == null && _finished == null && _result.Length == 0;

    /// <summary>Der Text für das Overlay.</summary>
    public string Text(DateTimeOffset now)
    {
        if (_current != null)
        {
            var elapsed = now - _current.Started;
            return $"{_current.Name}\n{Format(elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed)} · {BestText()}";
        }
        if (_finished != null) return $"{_finished.Name}\nErgebnis wird geladen …";
        return _result.Length > 0 ? _result : "Kein Raid oder Dungeon aktiv";
    }

    private string Describe(string name, RunResult run)
    {
        var time = $"{name} geschafft\n{Format(run.Duration)}";
        if (!run.FromBeginning) return $"{time} · ab Checkpoint";
        if (_bestLoaded && (_best == null || run.Duration < _best)) return $"{time} · neue Bestzeit!";
        return $"{time} · {BestText()}";
    }

    private string BestText() => _best is { } best ? $"Bestzeit {Format(best)}" : "Bestzeit –";

    private static string Format(TimeSpan time) => $"{(int)time.TotalHours}:{time:mm\\:ss}";
}
