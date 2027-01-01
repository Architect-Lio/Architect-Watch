using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Architect;

/// <summary>
/// Öffnet das Overlay sofort oder wartet unsichtbar, bis Destiny 2 startet. Es läuft immer nur ein Architect.
/// </summary>
public partial class App : Application
{
    /// <summary>Wartet auf Destiny 2. So startet Windows die App beim Anmelden.</summary>
    public const string WaitArgument = "--warten";

    /// <summary>Wartet auf den nächsten Start von Destiny 2, nachdem das Overlay geschlossen wurde.</summary>
    private const string WaitNextArgument = "--warten-naechstes";

    private readonly SingleInstance _instance = new();
    private DispatcherTimer? _waiting;
    private bool _sessionEnding;
    private bool _updateFailed;
    private bool _updating;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // Für ein Fenster, das sich einmal je Sekunde ändert, lohnt die Grafikkarte nicht: Ihr Treiber belegt mehr
        // Speicher als der ganze Rest der App. DIM zeichnet in eigenen Prozessen und ist davon nicht betroffen.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        if (e.Args is [Updater.InstallArgument, var target, var oldProcess] && int.TryParse(oldProcess, out var id))
        {
            Updater.Install(target, id, _instance);
            Shutdown();
            return;
        }
        var updated = e.Args.Contains(Updater.AfterUpdateArgument);
        _updateFailed = e.Args.Contains(Updater.FailedArgument);
        var next = e.Args.Contains(WaitNextArgument);
        var wait = next || e.Args.Contains(WaitArgument);

        // Nach dem Schließen oder einem Update ist der bisherige Architect noch einen Moment da.
        if (!_instance.TryTake(TimeSpan.FromSeconds(next || updated || _updateFailed ? 15 : 0)))
        {
            if (!wait) _instance.WakeOther();
            Shutdown();
            return;
        }
        _instance.OnWake(() => Dispatcher.BeginInvoke(ShowOverlay));

        if (updated) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => SingleInstance.Signal(Updater.AppReady).Set());
        if (!wait) ShowOverlay();
        else if (StartsWithGame()) WaitForGame(next);
        else
        {
            Autostart.Set(false);
            Shutdown();
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _sessionEnding = true;
        base.OnSessionEnding(e);
    }

    /// <summary>Schaut alle fünf Sekunden nach, ob Destiny 2 läuft. Dabei gibt es weder Fenster noch DIM.</summary>
    private void WaitForGame(bool next)
    {
        var ready = !next;
        _waiting = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _waiting.Tick += (_, _) =>
        {
            if (!GameProcess.IsRunning()) ready = true;
            else if (ready) ShowOverlay();
        };
        _waiting.Start();
    }

    private void ShowOverlay()
    {
        _waiting?.Stop();
        if (MainWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var window = new MainWindow(_updateFailed);
        window.Closed += (_, _) => Overlay_Closed();
        window.Show();
    }

    /// <summary>Beendet die App, damit die neue Version eingespielt werden kann.</summary>
    public void CloseForUpdate()
    {
        _updating = true;
        Shutdown();
    }

    private void Overlay_Closed()
    {
        if (_updating) return;
        // Ein neuer Prozess braucht viel weniger Speicher als dieser, in dem DIM gelaufen ist.
        if (!_sessionEnding && StartsWithGame())
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, WaitNextArgument) { UseShellExecute = false });
        Shutdown();
    }

    private static bool StartsWithGame()
    {
        try
        {
            return OverlaySettings.Load().StartMitSpiel;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
