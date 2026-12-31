namespace Architect;

/// <summary>Sorgt dafür, dass Architect je Benutzer nur einmal läuft. Ein zweiter Start holt das Overlay nach vorne.</summary>
public sealed class SingleInstance
{
    private const string Name = @"Local\Architect-Destiny-2-Overlay";

    private readonly Mutex _mutex = new(false, Name);
    private readonly EventWaitHandle _wake = new(false, EventResetMode.AutoReset, Name + "-zeigen");

    public bool TryTake(TimeSpan wait)
    {
        try
        {
            return _mutex.WaitOne(wait);
        }
        catch (AbandonedMutexException)
        {
            return true; // der andere wurde hart beendet
        }
    }

    public void Release() => _mutex.ReleaseMutex();

    public void WakeOther() => _wake.Set();

    public void OnWake(Action action) =>
        ThreadPool.RegisterWaitForSingleObject(_wake, (_, _) => action(), null, Timeout.Infinite, executeOnlyOnce: false);
}
