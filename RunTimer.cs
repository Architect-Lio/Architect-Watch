namespace Architect;

public enum TimerChange { None, Started, Stopped }

/// <summary>
/// Der Timer. Er folgt dem laufenden Raid oder Dungeon, bis man von Hand eingreift. Dann gehört er bis zur nächsten
/// Aktivität dem Benutzer.
/// </summary>
public class RunTimer(TimeProvider time)
{
    private long _since;
    private TimeSpan _before; // schon vergangen, als der Timer zuletzt loslief
    private bool _startedByHand;
    private DateTimeOffset _touched;

    private CurrentActivity? _run;
    private DateTimeOffset _runSeen;
    private bool _runEnded;
    private bool _handsOff; // in dieser Aktivität wurde von Hand eingegriffen

    public bool IsRunning { get; private set; }

    public TimeSpan Elapsed => IsRunning ? _before + time.GetElapsedTime(_since) : _before;

    // ---------- Von Hand ----------

    public void Toggle()
    {
        Touch();
        _startedByHand = !IsRunning;
        Set(Elapsed, !IsRunning);
    }

    public void Reset()
    {
        Touch();
        Set(TimeSpan.Zero, false);
    }

    private void Touch()
    {
        _touched = time.GetUtcNow();
        _handsOff = true;
    }

    // ---------- Von selbst ----------

    /// <summary>
    /// Übernimmt, was Bungie gerade meldet. Die Meldung kommt verspätet, deshalb zählt der Beginn der Aktivität und
    /// nicht der Moment der Abfrage. Left ist der Zeitpunkt, zu dem der Spieler sie verlassen hat, falls bekannt.
    /// </summary>
    public TimerChange Follow(CurrentActivity? activity, DateTimeOffset? left)
    {
        var now = time.GetUtcNow();
        if (activity == null)
        {
            if (_run == null || _runEnded) return TimerChange.None;
            _runEnded = true;
            if (_handsOff) return TimerChange.None;
            // Ohne Angabe zählt, wann der Spieler zuletzt darin war. Nach einem Ausfall läge "jetzt" weit daneben.
            var end = left > _run.Started && left <= now ? left.Value : _runSeen;
            Set(end - _run.Started, false);
            return TimerChange.Stopped;
        }

        _runSeen = now;
        if (activity != _run)
        {
            _run = activity;
            _handsOff = IsRunning && _startedByHand || _touched >= activity.Started;
        }
        else if (!_runEnded) return TimerChange.None;

        _runEnded = false;
        if (_handsOff) return TimerChange.None;
        _startedByHand = false;
        Set(now - activity.Started, true);
        return TimerChange.Started;
    }

    /// <summary>Ersetzt die gemessene Zeit durch die echte Dauer, wenn der Run geschafft wurde.</summary>
    public void Finish(CurrentActivity activity, RunResult result)
    {
        if (activity == _run && _runEnded && !_handsOff && result.Completed) Set(result.Duration, false);
    }

    /// <summary>Hört auf, der Aktivität zu folgen. Ein laufender Timer gehört ab dann dem Benutzer.</summary>
    public void StopFollowing()
    {
        _run = null;
        _startedByHand = IsRunning;
    }

    private void Set(TimeSpan elapsed, bool running)
    {
        _before = elapsed > TimeSpan.Zero ? elapsed : TimeSpan.Zero; // die Uhr des PCs kann nachgehen
        _since = time.GetTimestamp();
        IsRunning = running;
    }
}
