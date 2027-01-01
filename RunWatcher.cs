namespace Architect;

/// <summary>Verfolgt einen Raid oder Dungeon vom Start bis zum Ergebnis und vergleicht mit der Bestzeit.</summary>
public class RunWatcher(BungieTracker tracker, string bungieName, string apiKey)
{
    // So lange wird nach dem Ende auf den Eintrag in der Historie gewartet.
    private static readonly TimeSpan ResultTimeout = TimeSpan.FromMinutes(10);

    private CurrentActivity? _current;
    private CurrentActivity? _finished;
    private DateTimeOffset _finishedAt;
    // Die Bestzeit braucht viele Abfragen. Klappt sie nicht, wird nicht bei jeder Gelegenheit neu gefragt.
    private static readonly TimeSpan BestRetry = TimeSpan.FromMinutes(10);

    private DateTimeOffset _nextBest;
    private TimeSpan? _best;
    private bool _bestLoaded;
    private (CurrentActivity Activity, RunResult Run)? _done;
    private CurrentActivity? _over;
    private int _offline; // so oft hintereinander war der Spieler nicht im Spiel

    /// <summary>Kommt bei jeder Antwort von Bungie, noch bevor Name und Bestzeit geladen sind.</summary>
    public event Action<PlayerStatus>? Seen;

    /// <summary>Das Ergebnis eines beendeten Runs ist da, geschafft oder nicht.</summary>
    public event Action<CurrentActivity, RunResult>? Finished;

    /// <summary>Fragt Bungie einmal ab. Gibt true zurück, wenn gerade ein Run abgeschlossen wurde.</summary>
    public async Task<bool> PollAsync(DateTimeOffset now)
    {
        var status = await tracker.GetCurrentAsync(bungieName, apiKey);
        // Bungie meldet manchmal noch kurz einen Run, dessen Ergebnis schon da ist.
        if (status.Activity != null && status.Activity == _over) status = status with { Activity = null, Mode = PlayMode.Orbit };
        // Wer das Spiel mitten im Run schließt, hängt bei Bungie weiter darin fest. Einmal kann es ein Aussetzer sein.
        _offline = status.Offline ? _offline + 1 : 0;
        if (status.Activity != null && (_offline > 1 || _offline == 1 && _current == null))
            status = status with { Activity = null, Mode = PlayMode.Orbit };
        Seen?.Invoke(status);
        if (!status.Known && _current != null) return false; // weiß Bungie gerade nicht, also läuft der Run weiter

        if (status.Activity is { } activity)
        {
            if (activity != _current && activity != _finished) (_best, _bestLoaded, _nextBest) = (null, false, now);
            _current = activity;
            _finished = null;
            _done = null;
            await LoadNameAsync();
            if (!_bestLoaded && now >= _nextBest)
            {
                _nextBest = now + BestRetry;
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
        _over = _finished;
        _finished = null;
        Finished?.Invoke(_over, run);
        return run.Completed;
    }

    /// <summary>Lädt den Namen der angezeigten Aktivität, falls er in der gewählten Sprache noch fehlt.</summary>
    public async Task LoadNameAsync()
    {
        if ((_current ?? _finished ?? _done?.Activity) is { } shown) await tracker.LoadNameAsync(shown, apiKey);
    }

    /// <summary>True, wenn der letzte Run eine bekannte Bestzeit unterboten hat.</summary>
    public bool BeatBest => _done is { } done && _best != null && IsNewBest(done.Run);

    /// <summary>True, wenn es weder einen laufenden Run noch ein Ergebnis gibt.</summary>
    public bool IsIdle => _current == null && _finished == null && _done == null;

    /// <summary>Der Text für das Overlay.</summary>
    public string Text(DateTimeOffset now)
    {
        if (_current != null)
        {
            var elapsed = now - _current.Started;
            return $"{tracker.NameOf(_current)}\n{Format(elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed)} · {BestText()}";
        }
        if (_finished != null) return $"{tracker.NameOf(_finished)}\n{Texts.Get("ResultLoading")}";
        return _done is { } done ? Describe(tracker.NameOf(done.Activity), done.Run) : Texts.Get("NoActivity");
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
                BarSymbols.ForMode(_current.Mode, $"{tracker.NameOf(_current)}  {Format(elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed)}"),
                new(BarSymbols.Best, best),
            ];
        }
        if (_finished != null) return [BarSymbols.ForMode(_finished.Mode, $"{tracker.NameOf(_finished)}  …")];
        if (_done is not { } done) return [];

        return
        [
            BarSymbols.ForMode(done.Activity.Mode, tracker.NameOf(done.Activity)),
            new(BarSymbols.Done, Format(done.Run.Duration)),
            done.Run.FromBeginning == false ? new(BarSymbols.Checkpoint, Texts.Get("Checkpoint"))
                : IsNewBest(done.Run) ? new(BarSymbols.Best, Texts.Get("NewBestShort"))
                : new(BarSymbols.Best, best),
        ];
    }

    private bool IsNewBest(RunResult run) => _bestLoaded && run.FromBeginning == true && (_best == null || run.Duration < _best);

    private string Describe(string name, RunResult run)
    {
        var time = $"{Texts.Get("Cleared", name)}\n{Format(run.Duration)}";
        if (run.FromBeginning == false) return $"{time} · {Texts.Get("FromCheckpoint")}";
        if (IsNewBest(run)) return $"{time} · {Texts.Get("NewBest")}";
        return $"{time} · {BestText()}";
    }

    private string BestText() => Texts.Get("BestTime", _best is { } best ? Format(best) : "–");

    private static string Format(TimeSpan time) => $"{(int)time.TotalHours}:{time:mm\\:ss}";
}
